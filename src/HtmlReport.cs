using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace VeeamRestMonitor
{
    /// <summary>Creates a self-contained HTML file without external dependencies.</summary>
    public static class HtmlReport
    {
        static string E(string s) { return Fmt.Xml(s); }

        public static void Save(Snapshot x, Settings s, string file) { Write(file, Page(s, Body(x, s))); }

        public static void SaveError(string message, Settings s, string file)
        {
            var b = new StringBuilder();
            Header(b, s, s.Server, DateTimeOffset.Now, "");
            Banner(b, Level.Error, L.T("Keine Daten vom Veeam-Server", "No data from the Veeam server"), new[] { new KeyValuePair<Level, string>(Level.Error, message) });
            Write(file, Page(s, b.ToString()));
        }

        /// <summary>Write to a temporary file first, then swap: a web server never delivers half a page.</summary>
        static void Write(string file, string html)
        {
            file = Path.GetFullPath(file);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string tmp = file + ".tmp";
            File.WriteAllText(tmp, html, new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
        }

        static string Page(Settings s, string body)
        {
            string refresh = s.Watch > 0 ? "<meta http-equiv=\"refresh\" content=\"" + (int)Math.Max(60, s.Watch * 60) + "\">" : "";
            return "<!DOCTYPE html>\n<html lang=\"" + s.Lang + "\"><head><meta charset=\"utf-8\">"
                + "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">"
                + "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'\">"
                + refresh + "<title>Veeam " + E(s.Server) + "</title><style>" + Css + "</style></head><body><main>\n" + body
                + "\n</main><div id=\"tip\" role=\"tooltip\" hidden></div><script>" + Js + "</script></body></html>";
        }

        static void Header(StringBuilder b, Settings s, string name, DateTimeOffset now, string extra)
        {
            b.Append("<header><div><h1>").Append(E(name)).Append("</h1><p>Veeam Backup &amp; Replication").Append(E(extra)).Append("</p></div><p class=\"stamp\">")
             .Append(L.T("Stand ", "As of ")).Append(E(Fmt.Time(now))).Append("<br>").Append(L.T("Zeitraum: letzte ", "Period: last ")).Append(E(s.Interval)).Append("</p></header>\n");
        }

        static string Icon(Level l) { return "<span class=\"ico " + Cls(l) + "\" aria-hidden=\"true\">" + (l == Level.Ok ? "&#10003;" : l == Level.Warning ? "!" : "&#10005;") + "</span>"; }
        static string Cls(Level l) { return l == Level.Ok ? "good" : l == Level.Warning ? "warn" : "crit"; }

        static void Banner(StringBuilder b, Level l, string title, IEnumerable<KeyValuePair<Level, string>> findings)
        {
            b.Append("<section class=\"banner ").Append(Cls(l)).Append("\">").Append(Icon(l)).Append("<div><h2>").Append(E(title)).Append("</h2>");
            var list = findings.ToList();
            if (list.Count > 0)
            {
                b.Append("<ul>");
                foreach (var f in list) b.Append("<li>").Append(Badge(f.Key, f.Key == Level.Error ? L.T("Fehler", "Error") : L.T("Warnung", "Warning"))).Append(' ').Append(E(f.Value)).Append("</li>");
                b.Append("</ul>");
            }
            b.Append("</div></section>\n");
        }

        static string Badge(Level l, string text) { return "<span class=\"badge\">" + Icon(l) + E(text) + "</span>"; }

        static string ResultBadge(Result r)
        {
            switch (r)
            {
                case Result.Success: return Badge(Level.Ok, L.T("Erfolg", "Success"));
                case Result.Warning: return Badge(Level.Warning, L.T("Warnung", "Warning"));
                case Result.Failed: return Badge(Level.Error, L.T("Fehler", "Failed"));
            }
            return "<span class=\"muted\">–</span>";
        }

        static void Tile(StringBuilder b, string label, string value, string sub, Level? l)
        {
            b.Append("<div class=\"tile\"><div class=\"label\">").Append(E(label)).Append("</div><div class=\"value\">");
            if (l.HasValue && l != Level.Ok) b.Append(Icon(l.Value));
            b.Append(E(value)).Append("</div><div class=\"sub\">").Append(E(sub)).Append("</div></div>");
        }

        static string Body(Snapshot x, Settings s)
        {
            var b = new StringBuilder();
            Header(b, s, x.ServerName ?? x.Server, x.Now, x.Build != null ? " " + x.Build : "");
            Banner(b, x.Status, x.Status == Level.Ok ? L.T("Alles in Ordnung", "Everything is fine")
                : x.Status == Level.Warning ? L.T("Aufmerksamkeit erforderlich", "Needs attention") : L.T("Handlungsbedarf", "Action required"), x.Findings);

            bool jobs = s.View != "repos", repos = s.View != "jobs";
            b.Append("<section class=\"tiles\">");
            if (jobs)
            {
                int failed = x.JobsFailedInWindow, finished = x.Sessions.Count(n => n.Result != Result.None), ok = x.Sessions.Count(n => n.Result == Result.Success);
                Tile(b, L.T("Aktive Jobs", "Active jobs"), x.KnownJobs.Count(j => !j.Disabled).ToString(),
                     x.Jobs.Count(j => j.Running) + L.T(" laufen gerade, ", " running now, ") + x.KnownJobs.Count(j => j.Disabled) + L.T(" deaktiviert", " disabled"), null);
                Tile(b, L.T("Fehlerhafte Jobs", "Failed jobs"), failed.ToString(), x.JobsFailedNow + L.T(" davon weiterhin fehlerhaft", " still failing"),
                     x.JobsFailedNow > 0 ? Level.Error : failed > 0 ? Level.Warning : Level.Ok);
                Tile(b, L.T("Erfolgsquote", "Success rate"), finished > 0 ? Fmt.Percent(Math.Floor(1000.0 * ok / finished) / 10) : "–", ok + L.T(" von ", " of ") + finished + L.T(" Läufen", " runs"), null);
                Tile(b, L.T("Daten übertragen", "Data transferred"), x.Transferred.HasValue ? Fmt.Bytes(x.Transferred.Value) : "–",
                     x.Transferred.HasValue ? Fmt.Bytes(x.Read.Value) + L.T(" gelesen", " read")
                        + (x.Transferred > 0 && x.Read > x.Transferred ? ", " + L.T("Reduktion ", "reduction ") + Fmt.Num(x.Read.Value / x.Transferred.Value) + "×" : "") : L.T("nicht verfügbar", "not available"), null);
                double? h = x.LastSuccessHours;
                Tile(b, L.T("Letzter Erfolg", "Last success"), h.HasValue ? Fmt.Ago(TimeSpan.FromHours(h.Value)) : "–", Fmt.Time(x.LastSuccess), null);
            }
            if (repos)
            {
                RepoInfo t = x.TightestRepo;
                int off = x.UsedRepos.Count(r => r.Online == false);
                Tile(b, L.T("Repositories in Verwendung", "Repositories in use"), x.UsedRepos.Count(r => r.Online != false).ToString(), off + L.T(" offline, ", " offline, ") + x.Repos.Count(r => !r.InUse) + L.T(" ungenutzt", " unused"),
                     off > 0 ? Level.Error : Level.Ok);
                Tile(b, L.T("Geringster freier Speicher", "Lowest free space"), t != null ? Fmt.Percent(t.FreePercent.Value) : "–", t != null ? t.Name + ": " + t.FreeOfTotal + L.T(" frei", " free") : "", t != null ? (Level?)RepoLevel(t, s) : null);
            }
            b.Append("</section>\n");

            if (jobs) Charts(b, x);
            if (repos) RepoTable(b, x, s);
            if (jobs) { JobTable(b, x); ProblemTable(b, x); }
            if (s.View == "all") Infrastructure(b, x, s);
            b.Append("<footer>").Append(E("Veeam REST Monitor · API " + x.ApiVersion + " · " + x.Requests + " Requests · " + Fmt.Num(x.Seconds) + " s"));
            foreach (string n in x.Notes) b.Append("<br>").Append(E(L.T("Hinweis: ", "Note: ") + n));
            b.Append("</footer>");
            return b.ToString();
        }

        static Level RepoLevel(RepoInfo r, Settings s)
        {
            if (r.Online == false && r.InUse || r.FreePercent < s.FreeCrit) return Level.Error;
            return r.FreePercent < s.FreeWarn ? Level.Warning : Level.Ok;
        }

        // ---------------------------------------------------------------- Charts

        class Bucket { public DateTime From, To; public string Label; public int Ok, Warn, Fail; public double Bytes; }

        static List<Bucket> Buckets(Snapshot x)
        {
            DateTime from = x.Since.LocalDateTime, to = x.Now.LocalDateTime, t;
            double h = x.Window.TotalHours;
            Func<DateTime, DateTime> next;
            string fmt;
            if (h <= 3) { t = from.Date.AddHours(from.Hour).AddMinutes(from.Minute / 10 * 10); next = d => d.AddMinutes(10); fmt = "HH:mm"; }
            else if (h <= 48) { t = from.Date.AddHours(from.Hour); next = d => d.AddHours(1); fmt = "HH:mm"; }
            else if (h <= 24 * 62) { t = from.Date; next = d => d.AddDays(1); fmt = L.T("dd.MM.", "MM/dd"); }
            else { t = from.Date; next = d => d.AddDays(7); fmt = L.T("dd.MM.", "MM/dd"); }
            var l = new List<Bucket>();
            for (; t <= to; t = next(t)) l.Add(new Bucket { From = t, To = next(t), Label = t.ToString(fmt, CultureInfo.InvariantCulture) });
            foreach (var n in x.Sessions)
            {
                DateTime e = n.Ended.LocalDateTime;
                Bucket k = l.LastOrDefault(q => q.From <= e);
                if (k == null) continue;
                if (n.Result == Result.Success) k.Ok++; else if (n.Result == Result.Warning) k.Warn++; else if (n.Result == Result.Failed) k.Fail++;
                k.Bytes += n.Transferred;
            }
            return l;
        }

        static double NiceMax(double max, out int ticks)
        {
            double step = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(max, 1) / 2)));
            foreach (double f in new[] { 1.0, 2, 5, 10 }) if (max / (step * f) <= 4) { step *= f; break; }
            if (step < 1) step = 1;
            ticks = Math.Max(1, (int)Math.Ceiling(max / step));
            return ticks * step;
        }

        static void Charts(StringBuilder b, Snapshot x)
        {
            List<Bucket> k = Buckets(x);
            b.Append("<section class=\"charts\">");
            int ticks;
            double top = NiceMax(k.Max(q => q.Ok + q.Warn + q.Fail), out ticks);
            b.Append("<figure class=\"card\"><figcaption><h2>").Append(L.T("Jobläufe nach Endzeit", "Job runs by end time")).Append("</h2><div class=\"legend\">")
             .Append("<span><i class=\"k good\"></i>").Append(L.T("Erfolg", "Success")).Append("</span><span><i class=\"k warn\"></i>").Append(L.T("Warnung", "Warning"))
             .Append("</span><span><i class=\"k crit\"></i>").Append(L.T("Fehler", "Failed")).Append("</span></div></figcaption>");
            Plot(b, k, top, ticks, v => Fmt.Num(v), q => new[] { q.Ok, q.Warn, q.Fail }.Select(v => (double)v).ToArray(), new[] { "good", "warn", "crit" },
                q => q.Ok + " " + L.T("Erfolg", "success") + ", " + q.Warn + " " + L.T("Warnung", "warning") + ", " + q.Fail + " " + L.T("Fehler", "failed"));
            b.Append("</figure>");

            if (x.Transferred.HasValue)
            {
                double max = k.Max(q => q.Bytes), unit = 1;
                while (max / unit >= 1024) unit *= 1024;
                double topB = NiceMax(max / unit, out ticks) * unit;
                b.Append("<figure class=\"card\"><figcaption><h2>").Append(L.T("Übertragene Daten nach Endzeit", "Transferred data by end time")).Append("</h2></figcaption>");
                Plot(b, k, topB, ticks, v => Fmt.Bytes(v), q => new[] { q.Bytes }, new[] { "s1" }, q => Fmt.Bytes(q.Bytes));
                b.Append("</figure>");
            }
            b.Append("</section>\n<details class=\"card\"><summary>").Append(L.T("Diagrammdaten als Tabelle", "Chart data as table")).Append("</summary><div class=\"scroll\"><table><thead><tr><th>")
             .Append(L.T("Zeitraum ab", "Period from")).Append("</th><th class=\"n\">").Append(L.T("Erfolg", "Success")).Append("</th><th class=\"n\">").Append(L.T("Warnung", "Warning"))
             .Append("</th><th class=\"n\">").Append(L.T("Fehler", "Failed")).Append("</th><th class=\"n\">").Append(L.T("Übertragen", "Transferred")).Append("</th></tr></thead><tbody>");
            foreach (var q in k)
                b.Append("<tr><td>").Append(E(Fmt.Time(new DateTimeOffset(q.From)))).Append("</td><td class=\"n\">").Append(q.Ok).Append("</td><td class=\"n\">").Append(q.Warn).Append("</td><td class=\"n\">")
                 .Append(q.Fail).Append("</td><td class=\"n\">").Append(E(x.Transferred.HasValue ? Fmt.Bytes(q.Bytes) : "–")).Append("</td></tr>");
            b.Append("</tbody></table></div></details>\n");
        }

        static void Plot(StringBuilder b, List<Bucket> k, double top, int ticks, Func<double, string> fmt, Func<Bucket, double[]> val, string[] cls, Func<Bucket, string> tip)
        {
            b.Append("<div class=\"plot\"><div class=\"axis\">");
            for (int i = ticks; i >= 0; i--) b.Append("<span>").Append(E(fmt(top * i / ticks))).Append("</span>");
            b.Append("</div><div class=\"area\"><div class=\"grid\">");
            for (int i = ticks; i >= 0; i--) b.Append("<i></i>");
            b.Append("</div><div class=\"cols\">");
            foreach (var q in k)
            {
                double[] v = val(q);
                string range = q.Label + (q.To - q.From < TimeSpan.FromDays(1) ? "–" + q.To.ToString("HH:mm", CultureInfo.InvariantCulture) : "");
                b.Append("<div class=\"col\" tabindex=\"0\" data-tip=\"").Append(E(range + ": " + tip(q))).Append("\" aria-label=\"").Append(E(range + ": " + tip(q))).Append("\"><div class=\"stack\">");
                for (int i = v.Length - 1; i >= 0; i--)
                    if (v[i] > 0) b.Append("<b class=\"").Append(cls[i]).Append("\" style=\"height:").Append((v[i] / top * 100).ToString("0.###", CultureInfo.InvariantCulture)).Append("%\"></b>");
                b.Append("</div></div>");
            }
            b.Append("</div><div class=\"xaxis\">");
            int every = Math.Max(1, (int)Math.Ceiling(k.Count / 7.0));
            for (int i = 0; i < k.Count; i += every) b.Append("<span style=\"left:").Append(((i + 0.5) / k.Count * 100).ToString("0.##", CultureInfo.InvariantCulture)).Append("%\">").Append(E(k[i].Label)).Append("</span>");
            b.Append("</div></div></div>");
        }

        // ---------------------------------------------------------------- Tables

        static void Head(StringBuilder b, string title, params string[] cols)
        {
            b.Append("<section class=\"card\"><h2>").Append(E(title)).Append("</h2><div class=\"scroll\"><table><thead><tr>");
            foreach (string c in cols) b.Append(c.StartsWith(">") ? "<th class=\"n\">" + E(c.Substring(1)) : "<th>" + E(c)).Append("</th>");
            b.Append("</tr></thead><tbody>");
        }

        const double GB = 1024.0 * 1024 * 1024;
        static string Gb(double? v) { return v.HasValue && v >= 0 ? Fmt.Bytes(v.Value * GB) : "–"; }

        static void RepoTable(StringBuilder b, Snapshot x, Settings s)
        {
            Head(b, L.T("Backup-Repositories", "Backup repositories"), "Repository", L.T("Zustand", "State"), L.T("Belegung", "Usage"), L.T(">Frei %", ">Free %"), L.T(">Frei", ">Free"), L.T(">Kapazität", ">Capacity"), L.T(">Backups", ">Backups"));
            foreach (var r in x.Repos.OrderByDescending(r => r.InUse).ThenBy(r => r.FreePercent ?? 101).ThenBy(r => r.Name))
            {
                Level l = RepoLevel(r, s);
                string sub = string.Join(" · ", new[] { r.Type, r.Host, r.Path, r.ScaleOut != null ? "Scale-out: " + r.ScaleOut : null }.Where(v => !string.IsNullOrEmpty(v)));
                b.Append("<tr").Append(r.InUse ? "" : " class=\"dim\"").Append("><td><strong>").Append(E(r.Name)).Append("</strong><small>").Append(E(sub)).Append("</small>");
                if (r.SharesVolumeWith.Count > 0) b.Append("<small>").Append(E(L.T("Gleiches Laufwerk wie: ", "Same volume as: ") + string.Join(", ", r.SharesVolumeWith))).Append("</small>");
                b.Append("</td><td>");
                if (!r.InUse) b.Append("<span class=\"muted\">").Append(L.T("ungenutzt", "unused")).Append(r.Online == false ? ", offline" : "").Append("</span>");
                else b.Append(Badge(l, r.Online == false ? "Offline" : l == Level.Ok ? "Online" : L.T("Speicher knapp", "Low space")));
                if (r.OutOfDate) b.Append("<small>").Append(L.T("Komponenten veraltet", "Components out of date")).Append("</small>");
                b.Append("</td><td>");
                if (r.FreePercent.HasValue)
                {
                    string used = (100 - r.FreePercent.Value).ToString("0.#", CultureInfo.InvariantCulture);
                    string t = E(Fmt.Percent(100 - r.FreePercent.Value) + L.T(" belegt", " used"));
                    b.Append("<div class=\"meter ").Append(l == Level.Ok ? "s1" : Cls(l)).Append("\" role=\"img\" aria-label=\"").Append(t).Append("\" data-tip=\"").Append(t).Append("\"><b style=\"width:").Append(used).Append("%\"></b></div><small>").Append(E(r.FreeOfTotal + L.T(" frei", " free"))).Append("</small>");
                }
                else b.Append("<span class=\"muted\">").Append(L.T("keine Kapazitätsangabe", "no capacity reported")).Append("</span>");
                b.Append("</td><td class=\"n\">").Append(r.FreePercent.HasValue ? E(Fmt.Percent(r.FreePercent.Value)) : "–").Append("</td><td class=\"n\">").Append(E(r.FreePercent.HasValue ? Gb(r.FreeGB) : "–"))
                 .Append("</td><td class=\"n\">").Append(E(r.FreePercent.HasValue ? Gb(r.CapacityGB) : "–")).Append("</td><td class=\"n\">").Append(E(Gb(r.UsedGB))).Append("</td></tr>");
            }
            b.Append("</tbody></table></div></section>\n");
        }

        static int Rank(JobInfo j) { return j.Disabled ? 9 : j.LastResult == Result.Failed ? 0 : j.LastResult == Result.Warning ? 1 : j.Failed > 0 ? 2 : j.Running ? 3 : 4; }

        static string StatusText(JobInfo j)
        {
            if (j.Running) return L.T("läuft", "running") + (j.Progress > 0 ? " (" + j.Progress + " %)" : "");
            if (j.Disabled) return L.T("deaktiviert", "disabled");
            return j.Known ? L.T("bereit", "idle") : "–";
        }

        static void JobTable(StringBuilder b, Snapshot x)
        {
            Head(b, "Jobs", "Job", "Status", L.T("Ergebnis", "Result"), L.T("Letzter Start", "Last start"), L.T("Nächster Start", "Next start"), L.T(">Läufe", ">Runs"), L.T(">Fehler", ">Failed"), L.T(">Übertragen", ">Transferred"));
            foreach (var j in x.Jobs.OrderBy(Rank).ThenBy(j => j.Name, StringComparer.OrdinalIgnoreCase))
                b.Append("<tr").Append(j.Disabled ? " class=\"dim\"" : "").Append("><td><strong>").Append(E(j.Name)).Append("</strong><small>").Append(E(string.Join(" → ", new[] { j.Type, j.Repository }.Where(v => !string.IsNullOrEmpty(v)))))
                 .Append("</small></td><td>").Append(E(StatusText(j))).Append("</td><td>").Append(ResultBadge(j.LastResult)).Append("</td><td>").Append(E(Fmt.Time(j.LastRun))).Append("</td><td>").Append(E(j.Disabled ? "–" : Fmt.Time(j.NextRun)))
                 .Append("</td><td class=\"n\">").Append(j.Runs).Append("</td><td class=\"n\">").Append(j.Failed).Append("</td><td class=\"n\">").Append(E(x.Transferred.HasValue ? Fmt.Bytes(j.Transferred) : "–")).Append("</td></tr>");
            b.Append("</tbody></table></div></section>\n");
        }

        static void ProblemTable(StringBuilder b, Snapshot x)
        {
            List<SessionInfo> all = x.Sessions.Where(n => n.Result == Result.Failed || n.Result == Result.Warning).Reverse().ToList();
            if (all.Count == 0) return;
            Head(b, L.T("Fehler und Warnungen im Zeitraum", "Failures and warnings in period") + (all.Count > 100 ? L.T(" (neueste 100 von ", " (latest 100 of ") + all.Count + ")" : ""),
                 L.T("Beendet", "Ended"), "Job", L.T("Ergebnis", "Result"), L.T("Dauer", "Duration"), L.T("Meldung", "Message"));
            foreach (var n in all.Take(100))
                b.Append("<tr><td>").Append(E(Fmt.Time(n.Ended))).Append("</td><td>").Append(E(n.Name)).Append("</td><td>").Append(ResultBadge(n.Result)).Append("</td><td>")
                 .Append(E(Fmt.Span(n.Ended - n.Created))).Append("</td><td class=\"msg\">").Append(E(n.Message)).Append("</td></tr>");
            b.Append("</tbody></table></div></section>\n");
        }

        static void Fact(StringBuilder b, string label, string value, Level? l)
        {
            b.Append("<div><dt>").Append(E(label)).Append("</dt><dd>").Append(l.HasValue ? Badge(l.Value, value) : E(value)).Append("</dd></div>");
        }

        static void Infrastructure(StringBuilder b, Snapshot x, Settings s)
        {
            b.Append("<section class=\"card\"><h2>").Append(L.T("Infrastruktur und Sicherheit", "Infrastructure and security")).Append("</h2><dl>");
            if (x.Proxies != null)
            {
                int on = x.Proxies.Count(p => !p.Disabled && p.Online), all = x.Proxies.Count(p => !p.Disabled);
                Fact(b, L.T("Backup-Proxys online", "Backup proxies online"), on + L.T(" von ", " of ") + all, on < all ? Level.Warning : Level.Ok);
                int old = x.Proxies.Count(p => p.OutOfDate);
                if (old > 0) Fact(b, L.T("Proxys mit veralteten Komponenten", "Proxies out of date"), old.ToString(), null);
            }
            if (x.ConfigBackupChecked)
                Fact(b, L.T("Letzte Konfigurationssicherung", "Last configuration backup"), x.ConfigBackup.HasValue ? Fmt.Time(x.ConfigBackup) : L.T("keine gefunden", "none found"),
                     !x.ConfigBackup.HasValue || s.ConfigWarn > 0 && (x.Now - x.ConfigBackup.Value).TotalHours >= s.ConfigWarn ? Level.Warning : Level.Ok);
            if (x.MalwareInfected.HasValue)
                Fact(b, L.T("Malware-Ereignisse im Zeitraum", "Malware events in period"), x.MalwareInfected + L.T(" infiziert, ", " infected, ") + x.MalwareSuspicious + L.T(" verdächtig", " suspicious"),
                     x.MalwareInfected > 0 ? Level.Error : x.MalwareSuspicious > 0 ? Level.Warning : Level.Ok);
            if (x.LicenseStatus != null)
            {
                Fact(b, L.T("Lizenz", "License"), x.LicenseEdition + " (" + x.LicenseType + ")" + (x.LicenseExpires.HasValue ? L.T(", gültig bis ", ", valid until ") + Fmt.Time(x.LicenseExpires).Substring(0, 10) : ""),
                     x.LicenseStatus != "Valid" || x.LicenseDays < s.LicenseCrit ? Level.Error : x.LicenseDays < s.LicenseWarn ? Level.Warning : Level.Ok);
                if (x.LicenseTotal > 0) Fact(b, L.T("Lizenzinstanzen", "License instances"), Fmt.Num(x.LicenseUsed ?? 0) + L.T(" von ", " of ") + Fmt.Num(x.LicenseTotal.Value), null);
            }
            if (x.CertExpires.HasValue) Fact(b, L.T("TLS-Zertifikat gültig bis", "TLS certificate valid until"), Fmt.Time(x.CertExpires.Value).Substring(0, 10), null);
            b.Append("</dl></section>\n");
        }

        const string Css = @"
:root{color-scheme:light;--plane:#f9f9f9;--surface:#fff;--ink:#191919;--ink2:#666;--grid:#e7e7e7;--base:#c2c2c2;--ring:rgba(11,11,11,.1);--s1:#257de0;--good:#0aac23;--warn:#fbb315;--crit:#dc3c3d}
@media(prefers-color-scheme:dark){:root{color-scheme:dark;--plane:#0b0b0b;--surface:#191919;--ink:#efefef;--ink2:#9c9c9c;--grid:#303030;--base:#474747;--ring:rgba(255,255,255,.1);--s1:#338ced}}
*{box-sizing:border-box}body{margin:0;background:var(--plane);color:var(--ink);font:14px/1.45 system-ui,'Segoe UI',sans-serif}
main{max-width:1280px;margin:0 auto;padding:24px 20px 40px}h1{font-size:22px;margin:0;overflow-wrap:anywhere}h2{font-size:15px;margin:0}p{margin:0}
header{display:flex;justify-content:space-between;gap:16px;align-items:flex-end;margin-bottom:16px;flex-wrap:wrap}header p,.stamp{color:var(--ink2)}.stamp{text-align:right}
.card,.tile,.banner{background:var(--surface);border:1px solid var(--ring);border-radius:10px}.card{padding:16px;margin:0 0 16px}.card>h2{margin-bottom:10px}
.banner{display:flex;gap:16px;padding:18px;margin-bottom:16px;border-left:6px solid}.banner.good{border-left-color:var(--good)}.banner.warn{border-left-color:var(--warn)}.banner.crit{border-left-color:var(--crit)}
.banner h2{font-size:24px;line-height:36px}.banner>.ico{width:36px;height:36px;font-size:20px}.banner ul{list-style:none;margin:8px 0 0;padding:0}.banner li{margin:5px 0;overflow-wrap:anywhere}
.ico{display:inline-flex;flex:none;align-items:center;justify-content:center;width:16px;height:16px;border-radius:50%;font-size:11px;font-weight:700;color:#fff}.ico.good{background:var(--good)}.ico.warn{background:var(--warn);color:#0b0b0b}.ico.crit{background:var(--crit)}
.badge{display:inline-flex;gap:6px;align-items:center;white-space:nowrap}.banner .badge{font-weight:600;margin-right:4px}
.tiles{display:grid;grid-template-columns:repeat(auto-fit,minmax(150px,1fr));gap:12px;margin-bottom:16px}.tile{padding:14px 16px}.label,.sub{color:var(--ink2);font-size:13px}.value{font-size:23px;font-weight:600;line-height:1.35;display:flex;align-items:center;gap:8px}.sub{overflow-wrap:anywhere}
.charts{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,420px),1fr));gap:16px}figure{margin:0}figcaption{display:flex;justify-content:space-between;gap:8px;flex-wrap:wrap;margin-bottom:14px}
.legend{display:flex;gap:12px;color:var(--ink2);font-size:12px}.k{display:inline-block;width:10px;height:10px;border-radius:3px;margin-right:5px}.good.k,b.good{background:var(--good)}.warn.k,b.warn{background:var(--warn)}.crit.k,b.crit{background:var(--crit)}b.s1{background:var(--s1)}
.plot{display:flex;gap:8px;height:210px;padding-bottom:24px}.axis{display:flex;flex-direction:column;justify-content:space-between;text-align:right;color:var(--ink2);font-size:12px;font-variant-numeric:tabular-nums;white-space:nowrap}.axis span{line-height:0}
.area{position:relative;flex:1;min-width:0}.grid{position:absolute;inset:0;display:flex;flex-direction:column;justify-content:space-between}.grid i{height:0;border-top:1px solid var(--grid)}.grid i:last-child{border-color:var(--base)}
.cols{position:absolute;inset:0;display:flex}.col{flex:1;min-width:0;display:flex;justify-content:center;padding:0 1px}.col:hover,.col:focus-visible{background:var(--ring);outline:0}.stack{width:100%;max-width:24px;height:100%;display:flex;flex-direction:column;justify-content:flex-end}
.stack b{display:block;min-height:2px;flex:none;border-top:2px solid var(--surface);background-clip:padding-box}.stack b:first-child{border-top:0;border-radius:4px 4px 0 0}
.xaxis{position:absolute;left:0;right:0;top:100%;height:20px}.xaxis span{position:absolute;top:6px;transform:translateX(-50%);color:var(--ink2);font-size:12px;font-variant-numeric:tabular-nums;white-space:nowrap}
.scroll{overflow-x:auto}table{border-collapse:collapse;width:100%}th{text-align:left;color:var(--ink2);font-weight:500;font-size:12px;white-space:nowrap}th,td{padding:8px 10px 8px 0;border-bottom:1px solid var(--grid);vertical-align:top}tr:last-child td{border-bottom:0}
.n{text-align:right;font-variant-numeric:tabular-nums;white-space:nowrap}small{display:block;color:var(--ink2);font-size:12px;overflow-wrap:anywhere}.dim{opacity:.65}.muted{color:var(--ink2)}.msg{overflow-wrap:anywhere;min-width:220px}
.meter{--c:var(--s1);width:150px;height:8px;margin-top:6px;border-radius:4px;background:color-mix(in srgb,var(--c) 22%,var(--surface));overflow:hidden}.meter.warn{--c:var(--warn)}.meter.crit{--c:var(--crit)}.meter b{display:block;height:100%;background:var(--c);border-radius:4px}
dl{display:grid;grid-template-columns:repeat(auto-fit,minmax(230px,1fr));gap:14px;margin:0}dt{color:var(--ink2);font-size:13px}dd{margin:2px 0 0}summary{cursor:pointer;color:var(--ink2)}footer{color:var(--ink2);font-size:12px}
#tip{position:fixed;pointer-events:none;background:var(--ink);color:var(--surface);padding:5px 9px;border-radius:6px;font-size:12px;max-width:280px;z-index:9}
@media print{body{background:#fff}.card,.tile,.banner{break-inside:avoid}}";

        const string Js = @"(function(){var t=document.getElementById('tip');function show(e,x,y){var d=e.target.closest&&e.target.closest('[data-tip]');if(!d){t.hidden=true;return}t.textContent=d.getAttribute('data-tip');t.hidden=false;if(x==null){var r=d.getBoundingClientRect();x=r.left+r.width/2;y=r.top+20}
t.style.left=Math.max(4,Math.min(x+12,innerWidth-t.offsetWidth-8))+'px';t.style.top=Math.max(4,y-t.offsetHeight-10)+'px'}
document.addEventListener('mousemove',function(e){show(e,e.clientX,e.clientY)});document.addEventListener('focusin',function(e){show(e)});document.addEventListener('focusout',function(){t.hidden=true})})();";
    }
}
