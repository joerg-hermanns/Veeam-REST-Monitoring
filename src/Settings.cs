using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Xml;

namespace VeeamRestMonitor
{
    /// <summary>Alle Einstellungen. Reihenfolge: Standardwerte, Profil, PRTG-Umgebungsvariablen, Kommandozeile.</summary>
    public class Settings
    {
        public string Command = "";
        public string Profile;
        public string Server;
        public int Port = 9419;
        public string User;
        public string Password;
        public string ClientId;
        public string ClientSecret;
        public string Thumbprint;
        public bool Insecure;
        public string ApiVersion;
        public bool AdminChecks;

        public string Interval = "24h";
        public double FreeWarn = 15, FreeCrit = 5;
        public double AgeWarn = 30, AgeCrit = 78;
        public double LicenseWarn = 30, LicenseCrit = 7;
        public double ConfigWarn = 72;
        public bool IgnoreJobWarnings;
        public string ExcludeJobs = "", ExcludeRepos = "";

        public string View = "all";
        public int MaxRepos = 12;
        public bool Lookups;
        public string Lang = "de";
        public int Timeout = 50;

        public string Html;
        public bool Open;
        public double Watch;

        public TimeSpan Window { get { return Fmt.ParseInterval(Interval); } }

        // Diese Namen gelten gleichermaßen im Profil und (mit --) auf der Kommandozeile.
        static readonly string[] Flags = { "insecure", "admin-checks", "ignore-job-warnings", "lookups", "open" };
        static readonly string[] Stored = {
            "server", "port", "user", "password", "client-id", "client-secret", "thumbprint", "insecure", "api-version", "admin-checks",
            "interval", "free-warn", "free-crit", "age-warn", "age-crit", "license-warn", "license-crit", "config-warn",
            "ignore-job-warnings", "exclude-jobs", "exclude-repos", "max-repos", "lang" };
        static bool IsSecret(string n) { return n == "password" || n == "client-secret"; }

        public static Settings Parse(string[] args)
        {
            var s = new Settings();
            var cli = new List<KeyValuePair<string, string>>();
            bool prtgEnv = false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (!a.StartsWith("--"))
                {
                    if (i == 0) { s.Command = a.ToLowerInvariant(); continue; }
                    throw new MonitorException(L.T("Unerwarteter Parameter an Position " + (i + 1) + ". Optionen beginnen mit --; Werte mit Leerzeichen gehören in Anführungszeichen.",
                                                   "Unexpected argument at position " + (i + 1) + ". Options start with --; quote values containing spaces."));
                }
                string name = a.Substring(2).ToLowerInvariant(), value = null;
                int eq = name.IndexOf('=');
                if (eq > 0) { value = a.Substring(2 + eq + 1); name = name.Substring(0, eq); }
                if (name == "prtg-env") { prtgEnv = true; continue; }
                if (value == null)
                {
                    if (Array.IndexOf(Flags, name) >= 0) value = "true";
                    else if (i + 1 < args.Length) value = args[++i];
                    else throw new MonitorException(L.T("Wert fehlt für --" + name, "Missing value for --" + name));
                }
                if (name == "lang") L.English = value.Trim().ToLowerInvariant().StartsWith("en");
                if (name == "profile") s.Profile = value; else cli.Add(new KeyValuePair<string, string>(name, value));
            }

            bool hasServer = cli.Exists(delegate(KeyValuePair<string, string> k) { return k.Key == "server"; });
            if (s.Command != "setup")
            {
                if (s.Profile == null && !hasServer && !prtgEnv) s.Profile = "default";
                if (s.Profile != null) ProfileStore.Load(s.Profile, s);
            }
            if (prtgEnv) s.ApplyPrtgEnvironment();
            foreach (var kv in cli) s.Set(kv.Key, kv.Value);
            L.English = s.Lang == "en";
            s.Validate();
            return s;
        }

        void ApplyPrtgEnvironment()
        {
            string host = Environment.GetEnvironmentVariable("prtg_host");
            string user = Environment.GetEnvironmentVariable("prtg_windowsuser");
            string domain = Environment.GetEnvironmentVariable("prtg_windowsdomain");
            string pw = Environment.GetEnvironmentVariable("prtg_windowspassword");
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(pw))
                throw new MonitorException(L.T("--prtg-env: Keine Windows-Zugangsdaten übergeben. Im Sensor 'Umgebung' auf 'Platzhalter als Umgebungswerte setzen' stellen und Windows-Zugangsdaten am Gerät hinterlegen.",
                                               "--prtg-env: no Windows credentials received. Set the sensor's 'Environment' to 'Set placeholders as environment values' and configure Windows credentials on the device."));
            if (!string.IsNullOrEmpty(host)) SetServer(host);
            User = string.IsNullOrEmpty(domain) || user.Contains("\\") || user.Contains("@") ? user : domain + "\\" + user;
            Password = pw;
        }

        void SetServer(string v)
        {
            v = v.Trim().TrimEnd('/');
            if (v.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) v = v.Substring(8);
            // host:port, aber keine nackte IPv6-Adresse
            int c = v.LastIndexOf(':'), p;
            if (c > 0 && (v.IndexOf(':') == c || v[c - 1] == ']') && int.TryParse(v.Substring(c + 1), out p)) { Port = p; v = v.Substring(0, c); }
            if (Uri.CheckHostName(v.Trim('[', ']')) == UriHostNameType.Unknown)
                throw new MonitorException(L.T("Ungültiger Servername: " + v, "Invalid server name: " + v));
            Server = v;
        }

        static double D(string n, string v)
        {
            double d;
            if (!double.TryParse(v.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out d))
                throw new MonitorException(L.T("Zahl erwartet für --" + n + ": '" + v + "'", "Number expected for --" + n + ": '" + v + "'"));
            return d;
        }

        static bool B(string n, string v)
        {
            v = v.Trim().ToLowerInvariant();
            if (v == "true" || v == "on" || v == "yes" || v == "ja" || v == "1") return true;
            if (v == "false" || v == "off" || v == "no" || v == "nein" || v == "0") return false;
            throw new MonitorException(L.T("Ja/Nein-Wert erwartet für --" + n, "Boolean expected for --" + n));
        }

        public void Set(string n, string v)
        {
            switch (n)
            {
                case "server": SetServer(v); break;
                case "port": Port = (int)D(n, v); break;
                case "user": User = v; break;
                case "password": Password = v; break;
                case "client-id": ClientId = v; break;
                case "client-secret": ClientSecret = v; break;
                case "thumbprint": Thumbprint = NormalizeThumb(v); break;
                case "insecure": Insecure = B(n, v); break;
                case "api-version": ApiVersion = v.Trim() == "auto" ? null : v.Trim(); break;
                case "admin-checks": AdminChecks = B(n, v); break;
                case "interval": Interval = v; break;
                case "free-warn": FreeWarn = D(n, v); break;
                case "free-crit": FreeCrit = D(n, v); break;
                case "age-warn": AgeWarn = D(n, v); break;
                case "age-crit": AgeCrit = D(n, v); break;
                case "license-warn": LicenseWarn = D(n, v); break;
                case "license-crit": LicenseCrit = D(n, v); break;
                case "config-warn": ConfigWarn = D(n, v); break;
                case "ignore-job-warnings": IgnoreJobWarnings = B(n, v); break;
                case "exclude-jobs": ExcludeJobs = v; break;
                case "exclude-repos": ExcludeRepos = v; break;
                case "view": View = v.Trim().ToLowerInvariant(); break;
                case "max-repos": MaxRepos = (int)D(n, v); break;
                case "lookups": Lookups = B(n, v); break;
                case "lang": Lang = v.Trim().ToLowerInvariant().StartsWith("en") ? "en" : "de"; break;
                case "timeout": Timeout = (int)D(n, v); break;
                case "html": case "out": Html = v; break;
                case "open": Open = B(n, v); break;
                case "watch": Watch = D(n, v); break;
                default: throw new MonitorException(L.T("Unbekannte Option --" + n + " (siehe: VeeamRestMonitor.exe help)", "Unknown option --" + n + " (see: VeeamRestMonitor.exe help)"));
            }
        }

        public static string NormalizeThumb(string v)
        {
            var sb = new StringBuilder();
            foreach (char c in v.ToUpperInvariant()) if ("0123456789ABCDEF".IndexOf(c) >= 0) sb.Append(c);
            if (sb.Length == 0) return null;
            if (sb.Length != 64) throw new MonitorException(L.T("--thumbprint erwartet einen SHA-256-Fingerabdruck (64 Hexadezimalzeichen).", "--thumbprint expects a SHA-256 fingerprint (64 hex digits)."));
            return sb.ToString();
        }

        void Validate()
        {
            if (View != "all" && View != "jobs" && View != "repos")
                throw new MonitorException(L.T("--view muss all, jobs oder repos sein.", "--view must be all, jobs or repos."));
            if (Port < 1 || Port > 65535) throw new MonitorException(L.T("Ungültiger Port.", "Invalid port."));
            if (Timeout < 5 || Timeout > 890) throw new MonitorException(L.T("--timeout muss zwischen 5 und 890 Sekunden liegen.", "--timeout must be between 5 and 890 seconds."));
            if (MaxRepos < 0) MaxRepos = 0;
            TimeSpan w = Window; // prüft das Format
        }

        public void RequireCredentials()
        {
            if (string.IsNullOrEmpty(Server))
                throw new MonitorException(L.T("Kein Veeam-Server angegeben (--server oder --profile).", "No Veeam server specified (--server or --profile)."));
            if (!string.IsNullOrEmpty(ClientId) ? string.IsNullOrEmpty(ClientSecret) : string.IsNullOrEmpty(User) || string.IsNullOrEmpty(Password))
                throw new MonitorException(L.T("Zugangsdaten fehlen. Bitte zuerst 'VeeamRestMonitor.exe setup' ausführen.", "Credentials missing. Run 'VeeamRestMonitor.exe setup' first."));
        }

        internal IEnumerable<KeyValuePair<string, string>> StoredValues()
        {
            foreach (string n in Stored) yield return new KeyValuePair<string, string>(n, Read(n));
        }

        string Read(string n)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            switch (n)
            {
                case "server": return Server;
                case "port": return Port.ToString(c);
                case "user": return User;
                case "password": return Password;
                case "client-id": return ClientId;
                case "client-secret": return ClientSecret;
                case "thumbprint": return Thumbprint;
                case "insecure": return Insecure ? "true" : "false";
                case "api-version": return ApiVersion;
                case "admin-checks": return AdminChecks ? "true" : "false";
                case "interval": return Interval;
                case "free-warn": return FreeWarn.ToString(c);
                case "free-crit": return FreeCrit.ToString(c);
                case "age-warn": return AgeWarn.ToString(c);
                case "age-crit": return AgeCrit.ToString(c);
                case "license-warn": return LicenseWarn.ToString(c);
                case "license-crit": return LicenseCrit.ToString(c);
                case "config-warn": return ConfigWarn.ToString(c);
                case "ignore-job-warnings": return IgnoreJobWarnings ? "true" : "false";
                case "exclude-jobs": return ExcludeJobs;
                case "exclude-repos": return ExcludeRepos;
                case "max-repos": return MaxRepos.ToString(c);
                case "lang": return Lang;
            }
            return null;
        }

        /// <summary>
        /// Profile liegen in %ProgramData%\VeeamRestMonitor\profiles. Kennwörter sind per DPAPI (Maschinenbereich) verschlüsselt,
        /// damit auch der PRTG-Probe-Dienst (SYSTEM) sie lesen kann. Da DPAPI im Maschinenbereich jeden lokalen Prozess
        /// entschlüsseln lässt, schützt zusätzlich die Datei-ACL (SYSTEM, Administratoren, Ersteller).
        /// </summary>
        public static class ProfileStore
        {
            static readonly byte[] Entropy = Encoding.ASCII.GetBytes("VeeamRestMonitor/v1");

            public static string Dir
            {
                get
                {
                    string home = Environment.GetEnvironmentVariable("VRM_HOME");
                    if (string.IsNullOrEmpty(home)) home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "VeeamRestMonitor");
                    return Path.Combine(home, "profiles");
                }
            }

            public static string PathOf(string name)
            {
                if (name.Length == 0 || name.Length > 64 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains(".."))
                    throw new MonitorException(L.T("Ungültiger Profilname.", "Invalid profile name."));
                return Path.Combine(Dir, name + ".xml");
            }

            public static bool Exists(string name) { return File.Exists(PathOf(name)); }

            public static void Load(string name, Settings s)
            {
                string path = PathOf(name);
                var doc = new XmlDocument();
                doc.XmlResolver = null;
                try { doc.Load(path); }
                catch (UnauthorizedAccessException)
                {
                    throw new MonitorException(L.T("Kein Zugriff auf Profil '" + name + "' als " + Environment.UserName + ". Nur SYSTEM, Administratoren und der Ersteller dürfen es lesen.",
                                                   "Access to profile '" + name + "' denied for " + Environment.UserName + ". Only SYSTEM, administrators and its creator may read it."));
                }
                catch (IOException)
                {
                    // Bei fehlenden Ordnerrechten meldet Windows "nicht gefunden"; deshalb den Pfad nennen.
                    throw new MonitorException(L.T("Profil '" + name + "' nicht gefunden oder nicht lesbar (" + path + "). Bitte auf diesem Rechner 'VeeamRestMonitor.exe setup' ausführen.",
                                                   "Profile '" + name + "' not found or not readable (" + path + "). Run 'VeeamRestMonitor.exe setup' on this machine."));
                }
                catch (XmlException) { throw new MonitorException(L.T("Profil ist beschädigt: " + path, "Profile is corrupt: " + path)); }

                foreach (XmlNode n in doc.SelectNodes("/profile/set"))
                {
                    string key = n.Attributes["name"].Value, val = n.InnerText;
                    if (IsSecret(key))
                    {
                        try { val = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(val), Entropy, DataProtectionScope.LocalMachine)); }
                        catch (Exception ex)
                        {
                            if (!(ex is CryptographicException) && !(ex is FormatException)) throw;
                            throw new MonitorException(L.T("Kennwort im Profil nicht entschlüsselbar. Profile gelten nur auf dem Rechner, auf dem sie erstellt wurden – bitte 'setup' hier erneut ausführen.",
                                                           "Cannot decrypt the stored password. Profiles only work on the machine that created them - run 'setup' again here."));
                        }
                    }
                    s.Set(key, val);
                }
            }

            public static string Save(string name, Settings s)
            {
                string path = PathOf(name);
                IdentityReference me = WindowsIdentity.GetCurrent().User;
                IdentityReference[] ids = { new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), me };

                Directory.CreateDirectory(Dir);

                var fs = new FileSecurity();
                fs.SetAccessRuleProtection(true, false);
                foreach (var id in ids) fs.AddAccessRule(new FileSystemAccessRule(id, FileSystemRights.FullControl, AccessControlType.Allow));

                // Neu anlegen (mit ACL von Anfang an) statt überschreiben, damit nie eine offen lesbare Fassung existiert.
                string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var f = new FileStream(tmp, FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.None, fs))
                    using (var w = XmlWriter.Create(f, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) }))
                    {
                        w.WriteStartElement("profile");
                        foreach (var kv in s.StoredValues())
                        {
                            if (string.IsNullOrEmpty(kv.Value)) continue;
                            w.WriteStartElement("set");
                            w.WriteAttributeString("name", kv.Key);
                            w.WriteString(IsSecret(kv.Key)
                                ? Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(kv.Value), Entropy, DataProtectionScope.LocalMachine))
                                : kv.Value);
                            w.WriteEndElement();
                        }
                        w.WriteEndElement();
                    }
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                }
                catch (UnauthorizedAccessException)
                {
                    throw new MonitorException(L.T("Profil kann nicht gespeichert werden (" + path + "). Bitte die Eingabeaufforderung 'Als Administrator' starten.",
                                                   "Cannot save profile (" + path + "). Please run from an elevated prompt."));
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
                return path;
            }
        }
    }
}
