using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;

[assembly: AssemblyTitle("Veeam REST Monitor")]
[assembly: AssemblyProduct("Veeam REST Monitor")]
[assembly: AssemblyDescription("Dashboard and PRTG sensor for Veeam Backup & Replication")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace VeeamRestMonitor
{
    static class Program
    {
        static int Main(string[] args)
        {
            string cmd = args.Length > 0 && !args[0].StartsWith("--") ? args[0].ToLowerInvariant() : (args.Length > 0 ? "prtg" : "");
            // Die Hilfe wertet keine Einstellungen aus, soll aber --lang beachten.
            for (int i = 0; i < args.Length; i++)
                if (args[i].ToLowerInvariant() == "--lang=de" || args[i].ToLowerInvariant() == "--lang" && i + 1 < args.Length && args[i + 1].ToLowerInvariant() == "de") L.English = false;
            if (cmd == "help" || Array.IndexOf(args, "--help") >= 0) { Console.WriteLine(Help.Text); return 0; }
            if (cmd == "version") { Console.WriteLine(Assembly.GetExecutingAssembly().GetName().Version.ToString(3)); return 0; }
            if (cmd == "prtg") return Prtg(args);

            bool doubleClick = cmd == "" && !Console.IsInputRedirected;
            if (cmd == "" && !doubleClick) return Prtg(args); // PRTG ohne Parameter: nie auf Eingaben warten
            int rc;
            try
            {
                if (doubleClick) rc = Interactive();
                else if (cmd == "setup") rc = Setup.Run(Settings.Parse(args));
                else if (cmd == "html") rc = Html(Settings.Parse(args));
                else if (cmd == "test") rc = Test(Settings.Parse(args));
                else { Console.Error.WriteLine(Help.Text); rc = 2; }
            }
            catch (MonitorException ex) { Console.Error.WriteLine(L.T("Fehler: ", "Error: ") + ex.Message); rc = 1; }
            catch (Exception ex)
            {
                if (!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
                Console.Error.WriteLine(L.T("Fehler: ", "Error: ") + ex.Message); rc = 1;
            }
            if (doubleClick) { Console.WriteLine(); Console.Write(L.T("Eingabetaste zum Beenden …", "Press Enter to exit …")); Console.ReadLine(); }
            return rc;
        }

        static int _written;
        static void Emit(string xml)
        {
            if (Interlocked.Exchange(ref _written, 1) != 0) { Thread.Sleep(Timeout.Infinite); return; }
            byte[] b = Encoding.ASCII.GetBytes(xml); // bereits maskiert, dadurch unabhängig von der Codepage
            using (Stream o = Console.OpenStandardOutput()) o.Write(b, 0, b.Length);
        }

        /// <summary>Gibt unter allen Umständen genau ein gültiges PRTG-Dokument aus und endet mit Code 0.</summary>
        static int Prtg(string[] args)
        {
            try
            {
                Settings s = Settings.Parse(args.Length == 0 ? new[] { "prtg" } : args);
                // Notbremse, falls DNS oder ein tröpfelnder Server die normalen Zeitlimits umgeht
                using (new Timer(delegate
                {
                    Emit(PrtgWriter.Error(L.T("Zeitüberschreitung bei der Abfrage von ", "Timeout while querying ") + s.Server));
                    Environment.Exit(0);
                }, null, (s.Timeout + 3) * 1000, Timeout.Infinite))
                {
                    Snapshot x = Collector.Collect(s);
                    if (!string.IsNullOrEmpty(s.Html))
                    {
                        try { HtmlReport.Save(x, s, s.Html); }
                        catch (Exception ex)
                        {
                            if (!(ex is IOException) && !(ex is UnauthorizedAccessException) && !(ex is ArgumentException) && !(ex is NotSupportedException)) throw;
                            x.Add(Level.Warning, L.T("HTML-Seite nicht geschrieben: ", "HTML page not written: ") + ex.Message);
                        }
                    }
                    Emit(PrtgWriter.Write(x, s));
                }
            }
            catch (MonitorException ex) { Emit(PrtgWriter.Error(ex.Message)); }
            catch (Exception ex) { Emit(PrtgWriter.Error(L.T("Interner Fehler: ", "Internal error: ") + ex.GetType().Name + ": " + ex.Message)); }
            return 0;
        }

        static int Interactive()
        {
            Settings s;
            if (!Settings.ProfileStore.Exists("default"))
            {
                int rc = Setup.Run(new Settings());
                if (rc != 0) return rc;
            }
            s = Settings.Parse(new[] { "html", "--open" });
            return Html(s);
        }

        static int Html(Settings s)
        {
            string file = Path.GetFullPath(string.IsNullOrEmpty(s.Html) ? "veeam-dashboard.html" : s.Html);
            bool first = true;
            while (true)
            {
                try
                {
                    Snapshot x = Collector.Collect(s);
                    HtmlReport.Save(x, s, file);
                    Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") + "  " + PrtgWriter.Summary(x, s));
                    if (first) Console.WriteLine(L.T("Dashboard: ", "Dashboard: ") + file);
                }
                catch (MonitorException ex)
                {
                    // Eine veraltete "grüne" Seite wäre irreführend: Fehler sichtbar in die Datei schreiben.
                    HtmlReport.SaveError(ex.Message, s, file);
                    if (s.Watch <= 0) throw;
                    Console.Error.WriteLine(DateTime.Now.ToString("HH:mm:ss") + "  " + L.T("Fehler: ", "Error: ") + ex.Message);
                }
                if (first && s.Open) Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
                first = false;
                if (s.Watch <= 0) return 0;
                Thread.Sleep(TimeSpan.FromMinutes(Math.Max(1, s.Watch)));
            }
        }

        static int Test(Settings s)
        {
            Snapshot x = Collector.Collect(s);
            Console.WriteLine(L.T("Verbindung erfolgreich.", "Connection successful."));
            Console.WriteLine("  Server:        " + s.Server + ":" + s.Port + "  (API " + x.ApiVersion + (x.Build != null ? ", Build " + x.Build : "") + ")");
            Console.WriteLine("  Jobs:          " + x.Jobs.Count + L.T(", Läufe im Intervall: ", ", runs in interval: ") + x.Sessions.Count);
            Console.WriteLine("  Repositories:  " + x.Repos.Count);
            Console.WriteLine("  " + L.T("Abfrage:       ", "Query:         ") + x.Requests + " Requests, " + Fmt.Num(x.Seconds) + " s");
            Console.WriteLine("  Status:        " + x.Status);
            foreach (var f in x.Findings) Console.WriteLine("    - " + f.Value);
            foreach (string n in x.Notes) Console.WriteLine("    " + L.T("Hinweis: ", "Note: ") + n);
            return 0;
        }
    }
}
