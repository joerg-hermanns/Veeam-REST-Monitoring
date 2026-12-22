using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace VeeamRestMonitor
{
    /// <summary>Output for the PRTG sensor type "EXE/Script Advanced".</summary>
    public static class PrtgWriter
    {
        const int MaxChannels = 50;

        static string Clean(string s, int max)
        {
            s = (s ?? "").Replace('#', ' '); // PRTG cuts messages off at #
            return s.Length > max ? s.Substring(0, max - 1) + "…" : s;
        }

        public static string Error(string message)
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<prtg><error>1</error><text>" + Fmt.Xml(Clean(message, 1000)) + "</text></prtg>";
        }

        class Channels
        {
            readonly StringBuilder _sb = new StringBuilder();
            readonly HashSet<string> _names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public int Count { get { return _names.Count; } }

            public void Add(string name, double value, string unit, string extra)
            {
                name = Clean(name, 100);
                string unique = name;
                for (int i = 2; !_names.Add(unique); i++) unique = name + " (" + i + ")";
                bool isFloat = unit == "Percent" || unit == "TimeHours";
                _sb.Append("<result><channel>").Append(Fmt.Xml(unique)).Append("</channel><value>")
                   .Append(value.ToString(isFloat ? "0.##" : "0", CultureInfo.InvariantCulture)).Append("</value>");
                if (isFloat) _sb.Append("<float>1</float>");
                _sb.Append("<unit>").Append(unit).Append("</unit>");
                if (unit == "BytesDisk") _sb.Append("<volumesize>GigaByte</volumesize>");
                _sb.Append(extra).Append("</result>\r\n");
            }

            public void Count_(string name, double v) { Add(name, v, "Count", ""); }
            public override string ToString() { return _sb.ToString(); }
        }

        public static string Write(Snapshot x, Settings s)
        {
            const double GB = 1024.0 * 1024 * 1024;
            var c = new Channels();
            // The program evaluates all thresholds itself and condenses them into this channel. Reason: PRTG accepts limits
            // from the script only during the first scan; this way later profile changes still take effect immediately.
            if (s.Lookups) c.Add("Status", (int)x.Status, "Custom", "<valuelookup>veeamrestmonitor.status" + (L.English ? "" : ".de") + "</valuelookup>");
            else c.Add("Status", (int)x.Status, "Custom", "<customunit>(0=OK 1=Warn 2=Err)</customunit><limitmode>1</limitmode><limitmaxwarning>0.5</limitmaxwarning><limitmaxerror>1.5</limitmaxerror>");

            if (s.View != "repos")
            {
                c.Count_(L.T("Jobs laufend", "Jobs running"), x.Jobs.Count(j => j.Running));
                c.Count_(L.T("Jobs aktiviert", "Jobs enabled"), x.KnownJobs.Count(j => !j.Disabled));
                c.Count_(L.T("Jobs deaktiviert", "Jobs disabled"), x.KnownJobs.Count(j => j.Disabled));
                c.Count_(L.T("Jobs fehlerhaft (Intervall)", "Jobs failed (interval)"), x.JobsFailedInWindow);
                c.Count_(L.T("Jobs fehlerhaft (aktuell)", "Jobs failed (current)"), x.JobsFailedNow);
                c.Count_(L.T("Jobs mit Warnung (Intervall)", "Jobs with warnings (interval)"), x.JobsWarnedInWindow);
                c.Count_(L.T("Läufe erfolgreich (Intervall)", "Runs successful (interval)"), x.Sessions.Count(n => n.Result == Result.Success));
                if (x.Transferred.HasValue)
                {
                    c.Add(L.T("Daten übertragen (Intervall)", "Data transferred (interval)"), x.Transferred.Value, "BytesDisk", "");
                    c.Add(L.T("Daten gelesen (Intervall)", "Data read (interval)"), x.Read.Value, "BytesDisk", "");
                }
                if (x.LastSuccessHours.HasValue) c.Add(L.T("Zeit seit letztem Erfolg", "Time since last success"), x.LastSuccessHours.Value, "TimeHours", "");
            }
            int omitted = 0;
            if (s.View != "jobs")
            {
                List<RepoInfo> used = x.UsedRepos.ToList(), sized = used.Where(r => r.FreePercent.HasValue).ToList();
                c.Count_(L.T("Repositories in Verwendung", "Repositories in use"), used.Count(r => r.Online != false));
                c.Count_(L.T("Repositories offline", "Repositories offline"), used.Count(r => r.Online == false));
                if (sized.Count > 0)
                {
                    // If the values within a volume differ, the lowest free space and the largest capacity count.
                    List<List<RepoInfo>> volumes = x.UsedVolumes;
                    c.Add(L.T("Niedrigster freier Speicher", "Lowest free space"), sized.Min(r => r.FreePercent.Value), "Percent", "");
                    c.Add(L.T("Freier Speicher gesamt", "Total free space"), volumes.Sum(v => v.Min(r => r.FreeGB.Value)) * GB, "BytesDisk", "");
                    c.Add(L.T("Gesamtkapazität", "Total capacity"), volumes.Sum(v => v.Max(r => r.CapacityGB.Value)) * GB, "BytesDisk", "");
                }
                if (x.Proxies != null) c.Count_(L.T("Proxys offline", "Proxies offline"), x.Proxies.Count(p => !p.Disabled && !p.Online));
                if (x.MalwareInfected.HasValue) c.Count_(L.T("Malware-Ereignisse (Intervall)", "Malware events (interval)"), x.MalwareInfected.Value + x.MalwareSuspicious.Value);
                if (x.ConfigBackup.HasValue) c.Add(L.T("Alter Konfigurationssicherung", "Configuration backup age"), Math.Max(0, (x.Now - x.ConfigBackup.Value).TotalHours), "TimeHours", "");
                if (x.LicenseDays.HasValue) c.Add(L.T("Lizenz Resttage", "License days left"), Math.Floor(x.LicenseDays.Value), "Custom", "<customunit>" + L.T("Tage", "days") + "</customunit>");

                // Alphabetical, so the same repositories keep the same channels in every scan.
                int max = Math.Min(s.MaxRepos, (MaxChannels - c.Count) / 3);
                foreach (var r in sized.Take(max))
                {
                    c.Add(L.T("Frei % ", "Free % ") + r.Name, r.FreePercent.Value, "Percent", "");
                    c.Add(L.T("Frei ", "Free ") + r.Name, r.FreeGB.Value * GB, "BytesDisk", "");
                    c.Add(L.T("Kapazität ", "Capacity ") + r.Name, r.CapacityGB.Value * GB, "BytesDisk", "");
                }
                omitted = s.MaxRepos == 0 ? 0 : Math.Max(0, sized.Count - max);
            }

            string text = Summary(x, s);
            if (omitted > 0) text += L.T(" (" + omitted + " Repositories ohne eigenen Kanal)", " (" + omitted + " repositories without own channel)");
            return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<prtg>\r\n" + c + "<text>" + Fmt.Xml(Clean(text, 1900)) + "</text>\r\n</prtg>";
        }

        public static string Summary(Snapshot x, Settings s)
        {
            if (x.Findings.Count > 0) return string.Join("; ", x.Findings.Select(f => f.Value));
            var p = new List<string>();
            if (s.View != "repos")
            {
                p.Add(x.KnownJobs.Count(j => !j.Disabled) + L.T(" Jobs aktiviert", " jobs enabled"));
                p.Add(x.Sessions.Count + L.T(" Läufe in ", " runs in ") + s.Interval);
                if (x.Transferred.HasValue) p.Add(Fmt.Bytes(x.Transferred.Value) + L.T(" übertragen", " transferred"));
            }
            RepoInfo r = x.TightestRepo;
            if (s.View != "jobs" && r != null) p.Add(L.T("min. " + Fmt.Percent(r.FreePercent.Value) + " frei (" + r.Name + ")", "min. " + Fmt.Percent(r.FreePercent.Value) + " free (" + r.Name + ")"));
            return "OK - " + string.Join(", ", p);
        }
    }
}
