using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace VeeamRestMonitor
{
    public enum Level { Ok = 0, Warning = 1, Error = 2 }
    public enum Result { None, Success, Warning, Failed }

    public class JobInfo
    {
        public string Id, Name, Type, Status, Repository, RepositoryId, Message;
        public bool Known;          // in jobs/states enthalten
        public bool Disabled, Running;
        public Result LastResult;   // aktuell gültiges Ergebnis
        public DateTimeOffset? LastRun, NextRun;
        public int Runs, Failed, Warned, Succeeded;   // im Intervall
        public double Transferred;
        public int? Progress;
    }

    public class SessionInfo
    {
        public string Id, JobId, Name, Type, Message;
        public Result Result;
        public DateTimeOffset Created, Ended;
        public double Transferred, Read;
    }

    public class RepoInfo
    {
        public string Id, Name, Type, Host, Path, ScaleOut, ScaleOutId;
        public double? CapacityGB, FreeGB, UsedGB;
        public bool? Online;
        public bool OutOfDate, InUse;
        public double? FreePercent
        {
            // Objektspeicher meldet meist keine Kapazität; dort gibt es keinen sinnvollen Prozentwert.
            get { return CapacityGB > 0 && FreeGB >= 0 ? (double?)Math.Min(100, FreeGB.Value / CapacityGB.Value * 100) : null; }
        }
    }

    public class ProxyInfo { public string Name, Type, Host; public bool Disabled, Online, OutOfDate; }

    public class Snapshot
    {
        public string Server, ServerName, Build, ApiVersion;
        public DateTimeOffset Now, Since;
        public TimeSpan Window;
        public List<JobInfo> Jobs = new List<JobInfo>();
        public List<SessionInfo> Sessions = new List<SessionInfo>();
        public List<RepoInfo> Repos = new List<RepoInfo>();
        public List<ProxyInfo> Proxies;                 // null = nicht verfügbar
        public double? Transferred, Read, Processed;    // null = nicht verfügbar
        public int? MalwareInfected, MalwareSuspicious;
        public bool ConfigBackupChecked;
        public DateTimeOffset? ConfigBackup;
        public string LicenseStatus, LicenseEdition, LicenseType;
        public DateTimeOffset? LicenseExpires;
        public double? LicenseUsed, LicenseTotal;
        public DateTime? CertExpires;
        public DateTimeOffset? LastSuccess;
        public int Requests; public double Seconds;
        public List<string> Notes = new List<string>();     // fehlende Funktionen, kein Alarm
        public Level Status = Level.Ok;
        public List<KeyValuePair<Level, string>> Findings = new List<KeyValuePair<Level, string>>();

        public IEnumerable<JobInfo> KnownJobs { get { return Jobs.Where(j => j.Known); } }
        public IEnumerable<RepoInfo> UsedRepos { get { return Repos.Where(r => r.InUse); } }
        public int JobsFailedInWindow { get { return Jobs.Count(j => j.Failed > 0); } }
        public int JobsWarnedInWindow { get { return Jobs.Count(j => j.Warned > 0); } }
        public int JobsFailedNow { get { return Jobs.Count(j => !j.Disabled && j.LastResult == Result.Failed); } }
        public double? LastSuccessHours { get { return LastSuccess.HasValue ? (double?)Math.Max(0, (Now - LastSuccess.Value).TotalHours) : null; } }
        public RepoInfo TightestRepo { get { return UsedRepos.Where(r => r.FreePercent.HasValue).OrderBy(r => r.FreePercent.Value).FirstOrDefault(); } }
        public double? LicenseDays { get { return LicenseExpires.HasValue ? (double?)(LicenseExpires.Value - Now).TotalDays : null; } }

        public void Add(Level l, string text)
        {
            Findings.Add(new KeyValuePair<Level, string>(l, text));
            if (l > Status) Status = l;
        }
    }

    public static class Collector
    {
        // Sitzungstypen, die Sicherungs-/Replikationsläufe sind. Alle anderen (Wiederherstellung, Rescan, Wartung …) zählen nur,
        // wenn sie zu einem Job aus jobs/states gehören.
        static readonly HashSet<string> JobSessionTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "Job", "BackupJob", "ReplicaJob", "BackupCopyJob", "UnstructuredDataBackupCopy", "FileServerSave", "AgentBackup", "AgentPolicy",
            "SureBackup", "SureBackupContentScan", "SqlLogBackup", "OracleLogBackup", "PostgreSqlLogBackup" };

        public static Snapshot Collect(Settings s)
        {
            s.RequireCredentials();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            using (var c = new VeeamClient(s))
            {
                c.Login();
                var x = new Snapshot { Server = s.Server, ApiVersion = c.ApiVersion, Window = s.Window };
                // Zeitfenster anhand der Uhr des Backup-Servers bestimmen: unabhängig von Uhrabweichungen.
                x.Now = c.ServerNow ?? DateTimeOffset.UtcNow;
                x.Since = x.Now - x.Window;
                bool jobs = s.View != "repos", repos = s.View != "jobs", all = s.View == "all";

                List<object> jobStates = GetAll(c, x, "/api/v1/jobs/states");
                if (jobs)
                {
                    HashSet<string> excluded = ReadJobs(x, jobStates, s);
                    ReadSessions(c, x, s, excluded);
                    ReadTasks(c, x);
                    FinishJobs(x);
                }
                if (repos) ReadRepos(c, x, jobStates, s);
                if (all)
                {
                    Optional(x, "Proxys", "Proxies", () => ReadProxies(c, x));
                    Optional(x, "Malware-Ereignisse", "Malware events", () => ReadMalware(c, x));
                    Optional(x, "Konfigurationssicherung", "Configuration backup", () => ReadConfigBackup(c, x));
                    if (s.AdminChecks)
                    {
                        Optional(x, "Lizenz", "License", () => ReadLicense(c, x));
                        Optional(x, "Serverinformationen", "Server information", () =>
                        {
                            object o = c.Get("/api/v1/serverInfo");
                            x.ServerName = J.Str(o, "name"); x.Build = J.Str(o, "buildVersion");
                        });
                    }
                }
                x.CertExpires = c.CertExpires;
                Evaluate(x, s);
                x.Requests = c.Requests + 1; // inkl. Abmeldung
                x.Seconds = watch.Elapsed.TotalSeconds;
                return x;
            }
        }

        static List<object> GetAll(VeeamClient c, Snapshot x, string path)
        {
            bool cut;
            List<object> l = c.GetAll(path, out cut);
            if (cut) x.Add(Level.Warning, L.T("Zu viele Datensätze (" + path.Split('?')[0] + "), Werte unvollständig – kürzeres Intervall wählen",
                                              "Too many records (" + path.Split('?')[0] + "), values incomplete - use a shorter interval"));
            return l;
        }

        /// <summary>Zusatzdaten: fehlt der Endpunkt oder das Recht, ist das nur ein Hinweis. Jeder andere Fehler wird als Warnung gemeldet.</summary>
        static void Optional(Snapshot x, string de, string en, Action read)
        {
            try { read(); }
            catch (ApiException ex)
            {
                if (ex.NotAvailable || ex.Status == 400)
                    x.Notes.Add(L.T(de + ": mit dieser Veeam-Version oder Benutzerrolle nicht verfügbar", en + ": not available with this Veeam version or user role") + " (HTTP " + ex.Status + ")");
                else x.Add(Level.Warning, L.T(de + " nicht abrufbar: ", en + " not readable: ") + ex.Message);
            }
            catch (MonitorException ex) { x.Add(Level.Warning, L.T(de + " nicht abrufbar: ", en + " not readable: ") + ex.Message); }
        }

        static Result ParseResult(string s)
        {
            Result r;
            return Enum.TryParse(s, true, out r) ? r : Result.None;
        }

        static string Iso(DateTimeOffset t)
        {
            return Uri.EscapeDataString(t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        }

        static bool Is(string a, params string[] b) { return b.Any(v => string.Equals(a, v, StringComparison.OrdinalIgnoreCase)); }

        static HashSet<string> ReadJobs(Snapshot x, List<object> states, Settings s)
        {
            string[] ex = s.ExcludeJobs.Split(',');
            var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (object o in states)
            {
                var j = new JobInfo
                {
                    Id = J.Str(o, "id"), Name = J.Str(o, "name") ?? "?", Type = J.Str(o, "type"), Status = J.Str(o, "status"), Known = true,
                    Repository = J.Str(o, "repositoryName"), RepositoryId = J.Str(o, "repositoryId"),
                    LastResult = ParseResult(J.Str(o, "lastResult")), LastRun = J.Date(o, "lastRun"), NextRun = J.Date(o, "nextRun")
                };
                if (Fmt.MatchAny(ex, j.Name)) { excluded.Add(j.Id ?? ""); continue; }
                j.Disabled = Is(j.Status, "disabled");
                j.Running = Is(j.Status, "running", "starting", "stopping");
                double? p = J.Num(o, "progressPercent");
                if (j.Running && p.HasValue) j.Progress = (int)p.Value;
                x.Jobs.Add(j);
            }
            return excluded;
        }

        static void ReadSessions(VeeamClient c, Snapshot x, Settings s, HashSet<string> excluded)
        {
            string[] ex = s.ExcludeJobs.Split(',');
            var byId = new Dictionary<string, JobInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var j in x.Jobs) if (j.Id != null) byId[j.Id] = j;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Gezählt werden Läufe, die im Intervall BEENDET wurden – so geht auch ein sehr langer Lauf nicht verloren.
            foreach (object o in GetAll(c, x, "/api/v1/sessions?endedAfterFilter=" + Iso(x.Since) + "&orderColumn=EndTime&orderAsc=true"))
            {
                DateTimeOffset? end = J.Date(o, "endTime"), start = J.Date(o, "creationTime");
                if (!end.HasValue || !start.HasValue || end < x.Since || !Is(J.Str(o, "state"), "Stopped")) continue;
                object r = J.Get(o, "result");
                var n = new SessionInfo
                {
                    Id = J.Str(o, "id") ?? "", JobId = J.Str(o, "jobId") ?? J.Str(o, "activityId") ?? "", Name = J.Str(o, "name") ?? "?",
                    Type = J.Str(o, "sessionType"), Created = start.Value, Ended = end.Value,
                    Result = ParseResult(J.Str(r, "result")), Message = J.Str(r, "message")
                };
                bool known = byId.ContainsKey(n.JobId);
                if ((!known && !JobSessionTypes.Contains(n.Type ?? "")) || !seen.Add(n.Id)) continue;
                if (excluded.Contains(n.JobId) || Fmt.MatchAny(ex, n.Name)) continue;
                JobInfo j;
                if (!byId.TryGetValue(n.JobId, out j))
                {
                    // Jobtyp, den jobs/states dieser Version nicht liefert (oder inzwischen gelöschter Job)
                    j = new JobInfo { Id = n.JobId, Name = n.Name, Type = n.Type, Status = "–" };
                    if (n.JobId.Length > 0 && n.JobId != Guid.Empty.ToString()) byId[n.JobId] = j;
                    x.Jobs.Add(j);
                }
                x.Sessions.Add(n);
                j.Runs++;
                if (n.Result == Result.Failed) j.Failed++;
                else if (n.Result == Result.Warning) j.Warned++;
                else if (n.Result == Result.Success) j.Succeeded++;
            }
            x.Sessions.Sort((a, b) => a.Ended.CompareTo(b.Ended));

            foreach (var g in x.Sessions.GroupBy(n => n.JobId, StringComparer.OrdinalIgnoreCase))
            {
                JobInfo j;
                if (!byId.TryGetValue(g.Key, out j)) continue;
                SessionInfo last = g.Last();
                // Während ein Job erneut läuft, meldet Veeam "None"; dann gilt weiter das Ergebnis des letzten beendeten Laufs.
                if (!j.Known || j.LastResult == Result.None) j.LastResult = last.Result;
                if (!j.Known) j.LastRun = last.Created;
                if (last.Result != Result.Success) j.Message = last.Message;
            }
        }

        static void ReadTasks(VeeamClient c, Snapshot x)
        {
            if (string.CompareOrdinal(x.ApiVersion, "1.2") < 0)
            {
                x.Notes.Add(L.T("Übertragene Datenmenge: erst ab Veeam B&R 12.3 (API 1.2) verfügbar", "Transferred data: requires Veeam B&R 12.3 (API 1.2) or newer"));
                return;
            }
            x.Transferred = x.Read = x.Processed = 0;
            if (x.Sessions.Count == 0) return;
            var sessions = x.Sessions.ToDictionary(n => n.Id, StringComparer.OrdinalIgnoreCase);
            var jobs = x.Jobs.Where(j => !string.IsNullOrEmpty(j.Id)).GroupBy(j => j.Id, StringComparer.OrdinalIgnoreCase)
                             .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            // Zeitangaben der Task-Sitzungen enthalten keine Zeitzone. Deshalb grob filtern und exakt über die Sitzungs-ID zuordnen.
            DateTimeOffset from = x.Sessions.Min(n => n.Created).AddMinutes(-1);
            List<object> tasks;
            try { tasks = GetAll(c, x, "/api/v1/taskSessions?createdAfterFilter=" + Iso(from) + "&orderColumn=CreationTime&orderAsc=true"); }
            catch (ApiException ex)
            {
                if (!ex.NotAvailable) throw;
                x.Transferred = x.Read = x.Processed = null;
                x.Notes.Add(L.T("Übertragene Datenmenge nicht verfügbar", "Transferred data not available") + " (HTTP " + ex.Status + ")");
                return;
            }
            var seen = new HashSet<string>();
            foreach (object o in tasks)
            {
                SessionInfo n;
                if (!sessions.TryGetValue(J.Str(o, "sessionId") ?? "", out n) || !seen.Add(J.Str(o, "id") ?? "")) continue;
                object p = J.Get(o, "progress");
                double t = Math.Max(0, J.Num(p, "transferredSize") ?? 0), r = Math.Max(0, J.Num(p, "readSize") ?? 0);
                x.Transferred += t; x.Read += r; x.Processed += Math.Max(0, J.Num(p, "processedSize") ?? 0);
                n.Transferred += t; n.Read += r;
                JobInfo j;
                if (jobs.TryGetValue(n.JobId, out j)) j.Transferred += t;
            }
        }

        static void FinishJobs(Snapshot x)
        {
            foreach (var j in x.Jobs)
                if ((j.LastResult == Result.Success || j.LastResult == Result.Warning) && j.LastRun.HasValue && !j.Running
                    && (!x.LastSuccess.HasValue || j.LastRun > x.LastSuccess)) x.LastSuccess = j.LastRun;
            foreach (var n in x.Sessions)
                if ((n.Result == Result.Success || n.Result == Result.Warning) && (!x.LastSuccess.HasValue || n.Ended > x.LastSuccess)) x.LastSuccess = n.Ended;
        }

        static void ReadRepos(VeeamClient c, Snapshot x, List<object> jobStates, Settings s)
        {
            string[] ex = s.ExcludeRepos.Split(',');
            var targets = new HashSet<string>(jobStates.Select(o => J.Str(o, "repositoryId")).Where(v => v != null), StringComparer.OrdinalIgnoreCase);
            var list = new List<RepoInfo>();
            foreach (object o in GetAll(c, x, "/api/v1/backupInfrastructure/repositories/states"))
            {
                object d = J.Get(o, "scaleOutRepositoryDetails");
                var r = new RepoInfo
                {
                    Id = J.Str(o, "id") ?? "", Name = J.Str(o, "name") ?? "?", Type = J.Str(o, "type"), Host = J.Str(o, "hostName"), Path = J.Str(o, "path"),
                    CapacityGB = J.Num(o, "capacityGB"), FreeGB = J.Num(o, "freeGB"), UsedGB = J.Num(o, "usedSpaceGB"),
                    Online = J.Bool(o, "isOnline"), OutOfDate = J.Bool(o, "isOutOfDate") ?? false,
                    ScaleOut = J.Str(d, "membership"), ScaleOutId = J.Str(d, "scaleOutRepositoryId")
                };
                r.InUse = r.UsedGB > 0 || targets.Contains(r.Id) || (r.ScaleOutId != null && targets.Contains(r.ScaleOutId));
                if (!Fmt.MatchAny(ex, r.Name)) list.Add(r);
            }
            // Ein Scale-out-Repository fasst seine Extents zusammen – nicht doppelt zählen.
            var parents = new HashSet<string>(list.Where(r => r.ScaleOutId != null).Select(r => r.ScaleOutId), StringComparer.OrdinalIgnoreCase);
            x.Repos = list.Where(r => !parents.Contains(r.Id)).OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static void ReadProxies(VeeamClient c, Snapshot x)
        {
            if (string.CompareOrdinal(x.ApiVersion, "1.3") < 0) throw new ApiException(404, "");
            x.Proxies = GetAll(c, x, "/api/v1/backupInfrastructure/proxies/states").Select(o => new ProxyInfo
            {
                Name = J.Str(o, "name") ?? "?", Type = J.Str(o, "type"), Host = J.Str(o, "hostName"),
                Disabled = J.Bool(o, "isDisabled") ?? false, Online = J.Bool(o, "isOnline") ?? true, OutOfDate = J.Bool(o, "isOutOfDate") ?? false
            }).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static void ReadMalware(VeeamClient c, Snapshot x)
        {
            int inf = 0, sus = 0;
            foreach (object o in GetAll(c, x, "/api/v1/malwareDetection/events?detectedAfterTimeUtcFilter=" + Iso(x.Since)))
            {
                if (Is(J.Str(o, "state"), "FalsePositive")) continue;
                string v = J.Str(o, "severity");
                if (Is(v, "Infected")) inf++; else if (Is(v, "Suspicious")) sus++;
            }
            x.MalwareInfected = inf; x.MalwareSuspicious = sus;
        }

        static void ReadConfigBackup(VeeamClient c, Snapshot x)
        {
            // Über die Sitzungsliste statt /configBackup, weil letzteres Administratorrechte verlangt.
            object o = c.Get("/api/v1/sessions?typeFilter=ConfigurationBackup&resultFilter=Success&orderColumn=EndTime&orderAsc=false&skip=0&limit=1");
            object n = J.Arr(o, "data").FirstOrDefault();
            x.ConfigBackup = J.Date(n, "endTime") ?? J.Date(n, "creationTime");
            x.ConfigBackupChecked = true;
        }

        static void ReadLicense(VeeamClient c, Snapshot x)
        {
            if (string.CompareOrdinal(x.ApiVersion, "1.2") < 0) throw new ApiException(404, "");
            object o = c.Get("/api/v1/license");
            x.LicenseStatus = J.Str(o, "status"); x.LicenseEdition = J.Str(o, "edition"); x.LicenseType = J.Str(o, "type");
            x.LicenseExpires = J.Date(o, "expirationDate");
            object i = J.Get(o, "instanceLicenseSummary");
            x.LicenseUsed = J.Num(i, "usedInstancesNumber"); x.LicenseTotal = J.Num(i, "licensedInstancesNumber");
        }

        static string Names(IEnumerable<string> names)
        {
            List<string> l = names.ToList();
            return string.Join(", ", l.Take(5)) + (l.Count > 5 ? L.T(" und " + (l.Count - 5) + " weitere", " and " + (l.Count - 5) + " more") : "");
        }

        static void Group(Snapshot x, Level lv, IEnumerable<string> names, string de, string en)
        {
            List<string> l = names.ToList();
            if (l.Count > 0) x.Add(lv, l.Count + " " + L.T(de, en) + ": " + Names(l));
        }

        static void Evaluate(Snapshot x, Settings s)
        {
            if (s.View != "repos")
            {
                Group(x, Level.Error, x.Jobs.Where(j => !j.Disabled && j.LastResult == Result.Failed).Select(j => j.Name), "Job(s) fehlgeschlagen", "job(s) failed");
                Group(x, Level.Warning, x.Jobs.Where(j => j.Failed > 0 && (j.LastResult == Result.Success || j.LastResult == Result.Warning)).Select(j => j.Name),
                      "Job(s) nach Fehler wieder in Ordnung", "job(s) recovered after a failure");
                if (!s.IgnoreJobWarnings)
                    Group(x, Level.Warning, x.Jobs.Where(j => !j.Disabled && j.LastResult == Result.Warning && j.Failed == 0).Select(j => j.Name), "Job(s) mit Warnung", "job(s) with warnings");

                // "Keine Fehler" darf nicht "alles gut" heißen, wenn überhaupt nichts mehr läuft.
                if (x.Jobs.Any(j => !j.Disabled))
                {
                    double? age = x.LastSuccessHours;
                    if (!age.HasValue) x.Add(Level.Warning, L.T("Kein erfolgreicher Joblauf gefunden", "No successful job run found"));
                    else if (s.AgeCrit > 0 && age >= s.AgeCrit || s.AgeWarn > 0 && age >= s.AgeWarn)
                        x.Add(s.AgeCrit > 0 && age >= s.AgeCrit ? Level.Error : Level.Warning,
                              L.T("Letzter erfolgreicher Job ", "Last successful job ") + Fmt.Ago(TimeSpan.FromHours(age.Value)));
                }
                else x.Add(Level.Warning, L.T("Keine aktivierten Jobs gefunden", "No enabled jobs found"));
            }
            if (s.View != "jobs")
            {
                Group(x, Level.Error, x.UsedRepos.Where(r => r.Online == false).Select(r => r.Name), "Repository(s) offline", "repo(s) offline");
                foreach (var r in x.UsedRepos.Where(r => r.FreePercent.HasValue).OrderBy(r => r.FreePercent.Value))
                    if (r.FreePercent < s.FreeWarn || r.FreePercent < s.FreeCrit)
                        x.Add(r.FreePercent < s.FreeCrit ? Level.Error : Level.Warning, L.T("Repository " + r.Name + " nur noch " + Fmt.Percent(r.FreePercent.Value) + " frei",
                                                                                            "Repository " + r.Name + " has only " + Fmt.Percent(r.FreePercent.Value) + " free"));
            }
            if (x.Proxies != null)
                Group(x, Level.Warning, x.Proxies.Where(p => !p.Disabled && !p.Online).Select(p => p.Name), "Proxy(s) offline", "proxy server(s) offline");
            if (x.MalwareInfected > 0) x.Add(Level.Error, x.MalwareInfected + " " + L.T("Malware-Fund(e) (infiziert)", "malware detection(s) (infected)"));
            if (x.MalwareSuspicious > 0) x.Add(Level.Warning, x.MalwareSuspicious + " " + L.T("verdächtige Malware-Ereignisse", "suspicious malware event(s)"));
            if (x.ConfigBackupChecked && s.ConfigWarn > 0)
            {
                if (!x.ConfigBackup.HasValue) x.Add(Level.Warning, L.T("Keine erfolgreiche Konfigurationssicherung gefunden", "No successful configuration backup found"));
                else if ((x.Now - x.ConfigBackup.Value).TotalHours >= s.ConfigWarn)
                    x.Add(Level.Warning, L.T("Letzte Konfigurationssicherung ", "Last configuration backup ") + Fmt.Ago(x.Now - x.ConfigBackup.Value));
            }
            if (x.LicenseStatus != null && !Is(x.LicenseStatus, "Valid")) x.Add(Level.Error, L.T("Veeam-Lizenz ungültig: ", "Veeam license invalid: ") + x.LicenseStatus);
            else if (x.LicenseDays < s.LicenseWarn || x.LicenseDays < s.LicenseCrit)
                x.Add(x.LicenseDays < s.LicenseCrit ? Level.Error : Level.Warning, L.T("Veeam-Lizenz läuft in ", "Veeam license expires in ") + Math.Max(0, (int)x.LicenseDays.Value) + L.T(" Tagen ab", " days"));
            x.Findings = x.Findings.OrderByDescending(f => (int)f.Key).ToList();
        }
    }
}
