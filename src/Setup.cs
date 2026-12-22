using System;
using System.Text;

namespace VeeamRestMonitor
{
    public static class Setup
    {
        static string Ask(string label, string preset)
        {
            Console.Write(label + (string.IsNullOrEmpty(preset) ? "" : " [" + preset + "]") + ": ");
            string v = Console.ReadLine();
            if (v == null) throw new MonitorException(L.T("Eingabe abgebrochen.", "Input aborted."));
            return v.Trim().Length == 0 ? preset : v.Trim();
        }

        static bool Yes(string label, bool preset)
        {
            string v = Ask(label + L.T(" (j/n)", " (y/n)"), preset ? L.T("j", "y") : "n") ?? "";
            v = v.ToLowerInvariant();
            return v.StartsWith("j") || v.StartsWith("y");
        }

        static string AskSecret(string label)
        {
            Console.Write(label + ": ");
            if (Console.IsInputRedirected) return Console.ReadLine();
            var sb = new StringBuilder();
            while (true)
            {
                ConsoleKeyInfo k = Console.ReadKey(true);
                if (k.Key == ConsoleKey.Enter) { Console.WriteLine(); return sb.ToString(); }
                if (k.Key == ConsoleKey.Backspace) { if (sb.Length > 0) { sb.Length--; Console.Write("\b \b"); } }
                else if (k.KeyChar >= ' ') { sb.Append(k.KeyChar); Console.Write('*'); }
            }
        }

        public static int Run(Settings s)
        {
            bool interactive = s.Server == null || s.User == null && s.ClientId == null || s.Password == null && s.ClientSecret == null;
            Console.WriteLine();
            if (interactive)
            {
                s.Lang = L.Parse(Ask("Language / Sprache (en/de)", s.Lang));
                L.English = s.Lang == "en";
                Console.WriteLine();
            }
            Console.WriteLine(L.T("=== Veeam REST Monitor - Einrichtung ===", "=== Veeam REST Monitor - Setup ==="));
            Console.WriteLine(L.T("Werte in [Klammern] werden mit der Eingabetaste übernommen.", "Press Enter to accept values in [brackets]."));
            Console.WriteLine();

            string profile = s.Profile ?? "default";
            if (interactive) // sonst wurde alles per Parameter übergeben: Rückfragen auf das Nötige beschränken
            {
                s.Set("server", Ask(L.T("Veeam-Server (Name oder IP, ggf. :Port)", "Veeam server (name or IP, optionally :port)"), s.Server) ?? "");
                if (s.ClientId == null)
                {
                    s.User = Ask(L.T("Benutzer (z. B. DOMAIN\\svc-prtg-veeam)", "User (e.g. DOMAIN\\svc-prtg-veeam)"), s.User);
                    s.Password = AskSecret(L.T("Kennwort", "Password"));
                }
                else s.ClientSecret = AskSecret("Client Secret");
            }
            s.RequireCredentials();
            s.Timeout = Math.Max(s.Timeout, 60);

            Console.WriteLine();
            Console.WriteLine(L.T("[1/3] Verbindung und Zertifikat prüfen ...", "[1/3] Checking connection and certificate ..."));
            string version = CheckCertificate(s);
            Console.WriteLine("      OK, API " + version);
            s.ApiVersion = version;

            Console.WriteLine(L.T("[2/3] Anmelden und Daten lesen ...", "[2/3] Logging in and reading data ..."));
            Snapshot x = Collector.Collect(s);
            Console.WriteLine("      OK, " + x.Jobs.Count + " Jobs, " + x.Repos.Count + " Repositories");
            s.AdminChecks = HasAdminRights(s);
            Console.WriteLine("      " + (s.AdminChecks
                ? L.T("Konto hat Administratorrechte: Lizenzdaten werden mit überwacht. (Für alles andere genügt 'Veeam Backup Viewer'.)", "Account has administrator rights: license data will be monitored. ('Veeam Backup Viewer' is enough for everything else.)")
                : L.T("Konto hat nur Leserechte - gut so. Lizenzdaten sind damit nicht abrufbar.", "Account is read-only - good. License data is not available that way.")));

            if (interactive)
            {
                s.Interval = Ask(L.T("Auswertungsintervall (z. B. 24h, 7d)", "Evaluation interval (e.g. 24h, 7d)"), s.Interval);
                TimeSpan check = s.Window;
            }
            Console.WriteLine(L.T("[3/3] Profil speichern ...", "[3/3] Saving profile ..."));
            s.Timeout = 50;
            string path = Settings.ProfileStore.Save(profile, s);
            Console.WriteLine("      " + path);
            Console.WriteLine();
            string arg = profile == "default" ? "" : " --profile \"" + profile + "\"";
            Console.WriteLine(L.T("Fertig. So geht es weiter:", "Done. Next steps:"));
            Console.WriteLine(L.T("  Dashboard erzeugen:       VeeamRestMonitor.exe html --open", "  Create dashboard:         VeeamRestMonitor.exe html --open") + arg);
            Console.WriteLine(L.T("  Parameter im PRTG-Sensor: prtg --profile \"", "  PRTG sensor parameters:   prtg --profile \"") + profile + "\"");
            return 0;
        }

        static string CheckCertificate(Settings s)
        {
            bool explicitTrust = s.Thumbprint != null || s.Insecure;
            using (var c = new VeeamClient(s))
            {
                try { c.NegotiateVersion(); return c.ApiVersion; }
                catch (MonitorException)
                {
                    // Nur bei nicht vertrautem Zertifikat nachfragen; alle anderen Fehler durchreichen.
                    if (c.CertSha256 == null || c.CertTrustedByWindows || explicitTrust && s.Thumbprint == null || s.Thumbprint == c.CertSha256) throw;
                    Console.WriteLine();
                    Console.WriteLine(L.T("Der Server verwendet ein Zertifikat, dem Windows nicht vertraut (bei Veeam der Normalfall: selbstsigniert).",
                                          "The server uses a certificate Windows does not trust (normal for Veeam: self-signed)."));
                    Console.WriteLine("  " + L.T("Inhaber:  ", "Subject:  ") + c.CertSubject);
                    Console.WriteLine("  " + L.T("Gültig bis: ", "Valid until: ") + (c.CertExpires.HasValue ? c.CertExpires.Value.ToString("yyyy-MM-dd") : "?"));
                    Console.WriteLine("  SHA-256:  " + c.CertSha256);
                    if (!Yes(L.T("Diesem Zertifikat vertrauen? Künftig wird nur noch genau dieses akzeptiert", "Trust this certificate? From now on only this exact one is accepted"), false))
                        throw new MonitorException(L.T("Einrichtung abgebrochen, Zertifikat nicht bestätigt.", "Setup aborted, certificate not confirmed."));
                    s.Thumbprint = c.CertSha256;
                }
            }
            using (var c = new VeeamClient(s)) { c.NegotiateVersion(); return c.ApiVersion; }
        }

        static bool HasAdminRights(Settings s)
        {
            using (var c = new VeeamClient(s))
            {
                c.Login();
                try { c.Get("/api/v1/serverInfo"); return true; }
                catch (ApiException) { return false; }
            }
        }
    }

    public static class Help
    {
        public static string Text
        {
            get
            {
                return L.English ? En : De;
            }
        }

        const string De = @"Veeam REST Monitor - Dashboard und PRTG-Sensor für Veeam Backup & Replication 12/13

Aufruf:  VeeamRestMonitor.exe <Befehl> [Optionen]
         Doppelklick (ohne Befehl): Einrichtung beim ersten Start, danach Dashboard öffnen

Befehle
  setup                 Verbindung einrichten, testen und als Profil speichern
  test                  Verbindung testen und Kurzübersicht ausgeben
  html                  HTML-Dashboard erzeugen
  prtg                  Ausgabe für den PRTG-Sensor ""Programm/Skript (Erweitert)""

Verbindung
  --profile NAME        gespeichertes Profil (Standard: default)
  --server HOST[:PORT]  Veeam-Server (Standardport 9419)
  --user / --password   Zugangsdaten ohne Profil
  --client-id / --client-secret   Anwendungsanmeldung (Veeam 13.2+)
  --prtg-env            Server und Windows-Zugangsdaten aus PRTG-Umgebungswerten
  --thumbprint SHA256   nur genau diesem Zertifikat vertrauen
  --insecure            Zertifikatsprüfung abschalten (nicht empfohlen)
  --api-version V       z. B. 1.3-rev1 (Standard: automatisch)
  --admin-checks        Lizenz und Build abfragen (benötigt Administratorrolle)
  --timeout SEK         Gesamtzeitlimit (Standard 50)

Auswertung
  --interval 24h        Zeitraum: 90m, 24h, 7d ...
  --free-warn / --free-crit 15 / 5       freier Speicher in Prozent
  --age-warn / --age-crit 30 / 78        Stunden seit letztem erfolgreichen Job (0 = aus)
  --config-warn 72                       Alter der Konfigurationssicherung in Stunden (0 = aus)
  --license-warn / --license-crit 30 / 7 Lizenz-Resttage
  --ignore-job-warnings                  Jobs mit ""Warnung"" nicht melden
  --exclude-jobs ""Test*,Lab*""            Jobs ausnehmen
  --exclude-repos ""Alt*""                 Repositories ausnehmen
  --lang en|de                           Ausgabesprache (Standard: en)

PRTG
  --view all|jobs|repos Umfang des Sensors (Standard: all)
  --max-repos 12        Anzahl Repositories mit eigenen Kanälen
  --lookups             Statuskanal mit Lookup-Datei (siehe docs)
  --html DATEI          im selben Durchlauf zusätzlich das Dashboard schreiben

HTML
  --out DATEI           Zieldatei (Standard: veeam-dashboard.html)
  --open                im Browser öffnen
  --watch MINUTEN       laufend aktualisieren";

        const string En = @"Veeam REST Monitor - dashboard and PRTG sensor for Veeam Backup & Replication 12/13

Usage:   VeeamRestMonitor.exe <command> [options]
         Double-click (no command): setup on first start, afterwards opens the dashboard

Commands
  setup                 configure and test the connection, save it as a profile
  test                  test the connection and print a short overview
  html                  create the HTML dashboard
  prtg                  output for the PRTG ""EXE/Script Advanced"" sensor

Connection
  --profile NAME        saved profile (default: default)
  --server HOST[:PORT]  Veeam server (default port 9419)
  --user / --password   credentials without a profile
  --client-id / --client-secret   application login (Veeam 13.2+)
  --prtg-env            server and Windows credentials from PRTG environment values
  --thumbprint SHA256   trust exactly this certificate
  --insecure            disable certificate validation (not recommended)
  --api-version V       e.g. 1.3-rev1 (default: automatic)
  --admin-checks        query license and build (requires administrator role)
  --timeout SEC         overall time limit (default 50)

Evaluation
  --interval 24h        period: 90m, 24h, 7d ...
  --free-warn / --free-crit 15 / 5       free space in percent
  --age-warn / --age-crit 30 / 78        hours since last successful job (0 = off)
  --config-warn 72                       configuration backup age in hours (0 = off)
  --license-warn / --license-crit 30 / 7 license days left
  --ignore-job-warnings                  do not report jobs with ""Warning""
  --exclude-jobs ""Test*,Lab*""            exclude jobs
  --exclude-repos ""Old*""                 exclude repositories
  --lang en|de                           output language (default: en)

PRTG
  --view all|jobs|repos sensor scope (default: all)
  --max-repos 12        number of repositories with their own channels
  --lookups             status channel using the lookup file (see docs)
  --html FILE           also write the dashboard in the same run

HTML
  --out FILE            target file (default: veeam-dashboard.html)
  --open                open in browser
  --watch MINUTES       keep updating";
    }
}
