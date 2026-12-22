using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace VeeamRestMonitor
{
    /// <summary>Erwarteter Fehler mit verständlicher Meldung für den Anwender (kein Stacktrace).</summary>
    public class MonitorException : Exception
    {
        public MonitorException(string message) : base(message) { }
        public MonitorException(string message, Exception inner) : base(message, inner) { }
    }

    public static class L
    {
        /// <summary>Englisch ist Standard; Deutsch per --lang de oder im Profil.</summary>
        public static bool English = true;

        /// <summary>Sprachkürzel normalisieren: en/english, de/deutsch/german.</summary>
        public static string Parse(string v)
        {
            v = (v ?? "").Trim().ToLowerInvariant();
            if (v == "en" || v == "english" || v == "englisch") return "en";
            if (v == "de" || v == "deutsch" || v == "german") return "de";
            throw new MonitorException(T("Unbekannte Sprache '" + v + "'. Möglich sind en und de.", "Unknown language '" + v + "'. Use en or de."));
        }
        public static string T(string de, string en) { return English ? en : de; }
        public static CultureInfo Culture
        {
            get { return English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("de-DE"); }
        }
    }

    public static class Fmt
    {
        static readonly string[] Units = { "B", "KB", "MB", "GB", "TB", "PB" };

        public static string Bytes(double b)
        {
            int i = 0;
            while (Math.Abs(b) >= 1024 && i < Units.Length - 1) { b /= 1024; i++; }
            return b.ToString(i == 0 || b >= 100 ? "0" : (b >= 10 ? "0.#" : "0.##"), L.Culture) + " " + Units[i];
        }

        public static string Num(double v) { return v.ToString("#,0.#", L.Culture); }

        public static string Percent(double v) { return v.ToString("0.#", L.Culture) + " %"; }

        public static string Time(DateTimeOffset? t)
        {
            return t.HasValue ? t.Value.ToLocalTime().ToString(L.T("dd.MM.yyyy HH:mm", "yyyy-MM-dd HH:mm"), CultureInfo.InvariantCulture) : "–";
        }

        public static string Span(TimeSpan s)
        {
            if (s.TotalHours >= 48) return Num(s.TotalDays) + " " + L.T("Tage", "days");
            if (s.TotalHours >= 1) return Num(s.TotalHours) + " h";
            return Math.Max(0, (int)s.TotalMinutes) + " min";
        }

        /// <summary>"vor 8,3 Tagen" / "8.3 days ago"</summary>
        public static string Ago(TimeSpan s)
        {
            string v = Span(s);
            return L.English ? v + " ago" : "vor " + v + (v.EndsWith("Tage") ? "n" : "");
        }

        /// <summary>Intervall lesen: "24h", "7d", "90m"; eine reine Zahl bedeutet Stunden.</summary>
        public static TimeSpan ParseInterval(string s)
        {
            string t = (s ?? "").Trim().ToLowerInvariant();
            double factor = 60;
            if (t.EndsWith("m")) { factor = 1; t = t.Substring(0, t.Length - 1); }
            else if (t.EndsWith("h")) { t = t.Substring(0, t.Length - 1); }
            else if (t.EndsWith("d")) { factor = 1440; t = t.Substring(0, t.Length - 1); }
            double v;
            if (!double.TryParse(t.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v)
                || v * factor < 5 || v * factor > 366 * 1440)
                throw new MonitorException(L.T("Ungültiges Intervall '" + s + "'. Beispiele: 24h, 7d, 90m (5 Minuten bis 366 Tage).",
                                               "Invalid interval '" + s + "'. Examples: 24h, 7d, 90m (5 minutes to 366 days)."));
            return TimeSpan.FromMinutes(v * factor);
        }

        /// <summary>Text für XML/HTML maskieren. Nicht-ASCII wird zu Zeichenreferenzen, damit die Konsolen-Codepage egal ist.</summary>
        public static string Xml(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length + 16);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '&') sb.Append("&amp;");
                else if (c == '<') sb.Append("&lt;");
                else if (c == '>') sb.Append("&gt;");
                else if (c == '"') sb.Append("&quot;");
                else if (c == '\'') sb.Append("&#39;");
                else if (c == '\n' || c == '\r' || c == '\t') sb.Append(' ');
                else if (c < 32) { }
                else if (c < 127) sb.Append(c);
                else if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                { sb.Append("&#").Append(char.ConvertToUtf32(c, s[i + 1])).Append(';'); i++; }
                else if (char.IsSurrogate(c) || c >= 0xFFFE) { }
                else sb.Append("&#").Append((int)c).Append(';');
            }
            return sb.ToString();
        }

        /// <summary>Einfacher Platzhaltervergleich mit * (ohne Beachtung der Groß-/Kleinschreibung).</summary>
        public static bool Match(string pattern, string text)
        {
            string rx = "^" + System.Text.RegularExpressions.Regex.Escape(pattern.Trim()).Replace("\\*", ".*") + "$";
            return System.Text.RegularExpressions.Regex.IsMatch(text ?? "", rx,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline);
        }

        public static bool MatchAny(IEnumerable<string> patterns, string text)
        {
            foreach (string p in patterns) if (p.Trim().Length > 0 && Match(p, text)) return true;
            return false;
        }
    }

    /// <summary>Tolerante Zugriffe auf das von JavaScriptSerializer gelieferte Objektmodell.</summary>
    public static class J
    {
        public static object Get(object o, string key)
        {
            var d = o as Dictionary<string, object>;
            object v;
            return d != null && d.TryGetValue(key, out v) ? v : null;
        }

        public static string Str(object o, string key)
        {
            object v = Get(o, key);
            return v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static double? Num(object o, string key)
        {
            object v = Get(o, key);
            if (v == null || v is bool) return null;
            double d;
            return double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out d)
                ? (double?)d : null;
        }

        public static bool? Bool(object o, string key)
        {
            object v = Get(o, key);
            return v is bool ? (bool?)(bool)v : null;
        }

        public static DateTimeOffset? Date(object o, string key)
        {
            string s = Str(o, key);
            DateTimeOffset d;
            if (s == null || !DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out d)) return null;
            return d.Year < 2000 ? null : (DateTimeOffset?)d; // Veeam nutzt 0001/1900 als "leer"
        }

        public static object[] Arr(object o, string key)
        {
            return Get(o, key) as object[] ?? new object[0];
        }
    }
}
