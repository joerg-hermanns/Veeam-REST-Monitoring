using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Web.Script.Serialization;

namespace VeeamRestMonitor
{
    public class ApiException : MonitorException
    {
        public int Status;
        public ApiException(int status, string message) : base(message) { Status = status; }
        /// <summary>Endpunkt gibt es in dieser Veeam-Version nicht oder die Rolle darf ihn nicht lesen.</summary>
        public bool NotAvailable { get { return Status == 403 || Status == 404 || Status == 405 || Status == 501; } }
    }

    /// <summary>Schlanker, rein lesender Client für die Veeam Backup &amp; Replication REST API.</summary>
    public class VeeamClient : IDisposable
    {
        // Neueste zuerst. Neuere Veeam-Versionen akzeptieren ältere Revisionen weiterhin.
        public static readonly string[] KnownVersions = { "1.3-rev1", "1.3-rev0", "1.2-rev1", "1.2-rev0", "1.1-rev2", "1.1-rev1", "1.1-rev0" };
        const int PageSize = 500, MaxPages = 40;

        readonly Settings _s;
        readonly string _base;
        readonly DateTime _deadline;
        readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 64 };
        string _token;

        public string ApiVersion;
        public int Requests;
        public DateTimeOffset? ServerNow;
        public string CertSha256, CertSubject;
        public DateTime? CertExpires;
        public bool CertTrustedByWindows;

        public VeeamClient(Settings s)
        {
            _s = s;
            _base = "https://" + (s.Server.Contains(":") && !s.Server.StartsWith("[") ? "[" + s.Server + "]" : s.Server) + ":" + s.Port;
            _deadline = DateTime.UtcNow.AddSeconds(s.Timeout);
            ApiVersion = s.ApiVersion;
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            ServicePointManager.Expect100Continue = false;
        }

        bool ValidateCertificate(object sender, X509Certificate cert, X509Chain chain, SslPolicyErrors errors)
        {
            if (cert == null) return false;
            using (var sha = SHA256.Create()) CertSha256 = BitConverter.ToString(sha.ComputeHash(cert.GetRawCertData())).Replace("-", "");
            CertSubject = cert.Subject;
            CertExpires = new X509Certificate2(cert).NotAfter;
            CertTrustedByWindows = errors == SslPolicyErrors.None;
            if (_s.Insecure) return true;
            // Ein hinterlegter Fingerabdruck ist verbindlich, auch wenn Windows dem Zertifikat vertrauen würde.
            if (_s.Thumbprint != null) return string.Equals(_s.Thumbprint, CertSha256, StringComparison.OrdinalIgnoreCase);
            return CertTrustedByWindows;
        }

        object Send(string method, string path, string body, string basicAuth)
        {
            int remaining = (int)(_deadline - DateTime.UtcNow).TotalMilliseconds;
            if (remaining < 500) throw new MonitorException(TimeoutText());

            var r = (HttpWebRequest)WebRequest.Create(_base + path);
            r.Method = method;
            r.Accept = "application/json";
            r.UserAgent = "VeeamRestMonitor";
            r.Headers["x-api-version"] = ApiVersion;
            r.Proxy = null;                 // Backup-Server ist intern; spart die Proxy-Suche
            r.AllowAutoRedirect = false;
            r.KeepAlive = true;
            r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            r.Timeout = r.ReadWriteTimeout = remaining;
            r.ServerCertificateValidationCallback = ValidateCertificate;
            if (basicAuth != null) r.Headers["Authorization"] = "Basic " + basicAuth;
            else if (_token != null) r.Headers["Authorization"] = "Bearer " + _token;
            Requests++;
            try
            {
                if (method == "POST")
                {
                    byte[] data = Encoding.UTF8.GetBytes(body ?? "");
                    r.ContentType = "application/x-www-form-urlencoded";
                    r.ContentLength = data.Length;
                    using (Stream q = r.GetRequestStream()) q.Write(data, 0, data.Length);
                }
                using (var resp = (HttpWebResponse)r.GetResponse())
                {
                    if ((int)resp.StatusCode >= 300) throw new ApiException((int)resp.StatusCode, "HTTP " + (int)resp.StatusCode + " (" + path.Split('?')[0] + ")");
                    DateTimeOffset d;
                    if (DateTimeOffset.TryParse(resp.Headers["Date"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out d)) ServerNow = d;
                    using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        string text = sr.ReadToEnd();
                        return text.Length == 0 ? null : _json.DeserializeObject(text);
                    }
                }
            }
            catch (WebException ex) { throw Translate(ex, path); }
            catch (ArgumentException) { throw new MonitorException(L.T("Unerwartete Antwort von ", "Unexpected response from ") + path.Split('?')[0]); }
            catch (InvalidOperationException) { throw new MonitorException(L.T("Unerwartete Antwort von ", "Unexpected response from ") + path.Split('?')[0]); }
            catch (IOException ex) { throw new MonitorException(L.T("Verbindung abgebrochen: ", "Connection lost: ") + ex.Message); }
        }

        string TimeoutText()
        {
            return L.T("Zeitüberschreitung: " + _s.Server + " hat nicht innerhalb von " + _s.Timeout + " s vollständig geantwortet.",
                       "Timeout: " + _s.Server + " did not answer completely within " + _s.Timeout + " s.");
        }

        MonitorException Translate(WebException ex, string path)
        {
            string p = path.Split('?')[0], target = _s.Server + ":" + _s.Port;
            var resp = ex.Response as HttpWebResponse;
            if (resp != null)
            {
                int code = (int)resp.StatusCode;
                string msg = null;
                try
                {
                    using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) msg = J.Str(_json.DeserializeObject(sr.ReadToEnd()), "message");
                }
                catch (Exception) { /* Fehlertext ist optional */ }
                return new ApiException(code, "HTTP " + code + " " + p + (string.IsNullOrEmpty(msg) ? "" : ": " + msg));
            }
            switch (ex.Status)
            {
                case WebExceptionStatus.TrustFailure:
                case WebExceptionStatus.SecureChannelFailure:
                    if (CertSha256 != null && !_s.Insecure)
                        return new MonitorException(_s.Thumbprint != null
                            ? L.T("Das TLS-Zertifikat von " + target + " hat sich geändert (SHA-256 " + CertSha256 + "). Wenn das Zertifikat erneuert wurde, 'setup' erneut ausführen.",
                                  "The TLS certificate of " + target + " has changed (SHA-256 " + CertSha256 + "). If it was renewed, run 'setup' again.")
                            : L.T("Das TLS-Zertifikat von " + target + " ist nicht vertrauenswürdig (SHA-256 " + CertSha256 + "). 'setup' ausführen, um ihm gezielt zu vertrauen.",
                                  "The TLS certificate of " + target + " is not trusted (SHA-256 " + CertSha256 + "). Run 'setup' to trust it explicitly."));
                    return new MonitorException(L.T("TLS-Verbindung zu " + target + " fehlgeschlagen.", "TLS connection to " + target + " failed."));
                case WebExceptionStatus.NameResolutionFailure:
                    return new MonitorException(L.T("Servername " + _s.Server + " kann nicht aufgelöst werden (DNS).", "Cannot resolve server name " + _s.Server + " (DNS)."));
                case WebExceptionStatus.ConnectFailure:
                    return new MonitorException(L.T("Keine Verbindung zu " + target + ". Läuft der REST-API-Dienst von Veeam und ist der Port in der Firewall offen? (Veeam 13: alternativ Port 443)",
                                                    "Cannot connect to " + target + ". Is the Veeam REST API service running and the port open in the firewall? (Veeam 13: alternatively port 443)"));
                case WebExceptionStatus.Timeout:
                    return new MonitorException(TimeoutText());
            }
            return new MonitorException(L.T("Verbindungsfehler: ", "Connection error: ") + ex.Message);
        }

        /// <summary>
        /// Ermittelt die höchste gemeinsame API-Revision über den anonymen Endpunkt /serverTime – bewusst ohne Zugangsdaten,
        /// damit eine unpassende Version nie als fehlgeschlagene Anmeldung zählt.
        /// </summary>
        public void NegotiateVersion()
        {
            if (!string.IsNullOrEmpty(ApiVersion)) return;
            ApiException last = null;
            foreach (string v in KnownVersions)
            {
                ApiVersion = v;
                try { Send("GET", "/api/v1/serverTime", null, null); return; }
                catch (ApiException ex)
                {
                    if (ex.Status == 401 || ex.Status == 403) return; // Version akzeptiert, Endpunkt aber geschützt
                    if (ex.Status >= 500 && ex.Status != 501) { ApiVersion = null; throw; }
                    last = ex;
                }
                catch { ApiVersion = null; throw; }
            }
            ApiVersion = null;
            throw new MonitorException(L.T("Der Server unterstützt keine bekannte API-Version (Veeam B&R 12 oder neuer erforderlich). ",
                                           "The server supports no known API version (Veeam B&R 12 or newer required). ") + last.Message);
        }

        public void Login()
        {
            NegotiateVersion();
            try
            {
                object t;
                if (!string.IsNullOrEmpty(_s.ClientId))
                {
                    string basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(Uri.EscapeDataString(_s.ClientId) + ":" + Uri.EscapeDataString(_s.ClientSecret)));
                    t = Send("POST", "/api/oauth2/token", "grant_type=client_credentials", basic);
                }
                else t = Send("POST", "/api/oauth2/token", "grant_type=password&username=" + Uri.EscapeDataString(_s.User) + "&password=" + Uri.EscapeDataString(_s.Password), null);
                _token = J.Str(t, "access_token");
            }
            catch (ApiException ex)
            {
                if (ex.Status == 400 || ex.Status == 401 || ex.Status == 403)
                    throw new ApiException(ex.Status, L.T("Anmeldung an Veeam abgelehnt. Benutzer, Kennwort und Rolle prüfen; bei aktiver MFA muss das Konto als Dienstkonto markiert sein. (",
                                                          "Veeam rejected the login. Check user, password and role; with MFA enabled the account must be marked as a service account. (") + ex.Message + ")");
                throw;
            }
            if (string.IsNullOrEmpty(_token)) throw new MonitorException(L.T("Veeam hat kein Zugriffstoken geliefert.", "Veeam returned no access token."));
        }

        public object Get(string path) { return Send("GET", path, null, null); }

        /// <summary>Alle Seiten einer Liste lesen. truncated wird gesetzt, wenn die Sicherheitsgrenze erreicht ist.</summary>
        public List<object> GetAll(string path, out bool truncated)
        {
            var list = new List<object>();
            truncated = false;
            string sep = path.Contains("?") ? "&" : "?";
            for (int page = 0; ; page++)
            {
                if (page == MaxPages) { truncated = true; break; }
                object o = Get(path + sep + "skip=" + list.Count + "&limit=" + PageSize);
                object[] data = J.Arr(o, "data");
                list.AddRange(data);
                double? total = J.Num(J.Get(o, "pagination"), "total");
                if (data.Length == 0 || (total.HasValue ? list.Count >= total.Value : data.Length < PageSize)) break;
            }
            return list;
        }

        public void Dispose()
        {
            if (_token == null) return;
            // Sitzung sauber beenden, damit sich auf dem Backup-Server keine Tokens ansammeln.
            try { Send("POST", "/api/oauth2/logout", "", null); } catch (MonitorException) { }
            _token = null;
        }
    }
}
