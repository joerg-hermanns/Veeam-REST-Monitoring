"""End-to-end tests against the mock server. Usage: python tests/run_tests.py [path to EXE]"""
import hashlib, os, re, ssl, subprocess, sys, tempfile, time, unittest
import xml.etree.ElementTree as ET
from pathlib import Path
sys.path.insert(0, str(Path(__file__).parent))
import mock_veeam

EXE = str(Path(sys.argv.pop(1) if len(sys.argv) > 1 and sys.argv[1].endswith(".exe") else Path(__file__).parents[1] / "dist" / "VeeamRestMonitor.exe").resolve())
TMP = tempfile.mkdtemp(prefix="vrm")
PW = "gehe&im+ä"
ENV = dict(os.environ, VRM_HOME=TMP)
GB = 1024 ** 3


def run(*a, stdin=None, env=None):
    r = subprocess.run([EXE, *a], capture_output=True, input=stdin, env=env or ENV, timeout=60)
    return r.returncode, r.stdout, r.stderr


class T(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.s = mock_veeam.start(TMP); cls.host = "127.0.0.1:%d" % cls.s.server_address[1]
        cls.thumb = hashlib.sha256(ssl.PEM_cert_to_DER_cert(Path(TMP, "c.pem").read_text())).hexdigest()

    def prtg(self, user, *a, server=None):
        rc, out, _ = run("prtg", "--server", server or self.host, "--user", user, "--password", PW, "--thumbprint", self.thumb, *(() if "--lang" in a else ("--lang", "de")), *a)
        self.assertEqual(rc, 0); out.decode("ascii")
        x = ET.fromstring(out)
        ch = {r.findtext("channel"): float(r.findtext("value")) for r in x.findall("result")}
        self.assertEqual(len(ch), len(x.findall("result"))); self.assertLessEqual(len(ch), 50)
        return ch, x.findtext("text"), x.findtext("error")

    def test_ok(self):
        c, t, e = self.prtg("ok", "--admin-checks")
        self.assertIsNone(e); self.assertEqual(c["Status"], 0, t); self.assertTrue(t.startswith("OK"))
        self.assertEqual((c["Jobs laufend"], c["Jobs aktiviert"], c["Jobs deaktiviert"]), (1, 7, 1))
        # 8 jobs with one run each in the window (10+20+..+80 GB, two tasks with half each) + long agent run with 5 GB
        self.assertEqual(c["Läufe erfolgreich (Intervall)"], 9)
        self.assertEqual(c["Daten übertragen (Intervall)"], 365 * GB)
        self.assertEqual(c["Daten gelesen (Intervall)"], 730 * GB)
        self.assertEqual(c["Jobs fehlerhaft (Intervall)"], 0)          # a failed restore does not count
        self.assertEqual(c["Repositories in Verwendung"], 5)           # without the unused default repository and the SOBR aggregate
        self.assertAlmostEqual(c["Niedrigster freier Speicher"], 3000 / 8192 * 100, 1)
        self.assertNotIn("Frei % Wasabi Offsite", c); self.assertIn("Frei % NAS Außenstelle", c)
        # capacity next to free space: per repository and in total (SOBR aggregate and unused repository excluded)
        self.assertEqual(c["Kapazität NAS Außenstelle"], 8192 * GB); self.assertEqual(c["Frei NAS Außenstelle"], 3000 * GB)
        self.assertEqual(c["Gesamtkapazität"], (20480 + 2 * 40960 + 8192) * GB); self.assertNotIn("Kapazität Wasabi Offsite", c)
        self.assertEqual(c["Lizenz Resttage"], 200)
        self.assertNotIn("ok", self.s.tokens.values())               # logged out cleanly

    def test_interval(self):
        c, _, _ = self.prtg("ok", "--interval", "7d")
        self.assertEqual(c["Läufe erfolgreich (Intervall)"], 25)

    def test_crit(self):
        c, t, e = self.prtg("crit", "--admin-checks")
        self.assertIsNone(e); self.assertEqual(c["Status"], 2)
        self.assertEqual((c["Jobs fehlerhaft (Intervall)"], c["Jobs fehlerhaft (aktuell)"], c["Jobs mit Warnung (Intervall)"]), (2, 1, 1))
        self.assertEqual((c["Repositories offline"], c["Proxys offline"], c["Malware-Ereignisse (Intervall)"]), (1, 1, 1))
        for s in ("SQL-Server", "Exchange", "Extent A", "Hauptrepository", "NAS Außenstelle", "Lizenz", "Konfigurationssicherung"): self.assertIn(s, t)
        self.assertNotIn("#", t); self.assertIn("2,9 % frei (1,17 TB von 40 TB)", t)

    def test_thresholds_and_excludes(self):
        c, t, _ = self.prtg("crit", "--exclude-jobs", "SQL*,Exch*", "--exclude-repos", "NAS*,Extent*", "--free-warn", "10", "--ignore-job-warnings", "--config-warn", "0")
        self.assertEqual(c["Status"], 1, t); self.assertEqual(c["Jobs fehlerhaft (Intervall)"], 0)

    def test_viewer_role(self):
        c, t, e = self.prtg("viewer")
        self.assertIsNone(e); self.assertEqual(c["Status"], 0, t); self.assertNotIn("Malware-Ereignisse (Intervall)", c)

    def test_paging(self):
        c, t, _ = self.prtg("busy"); self.assertEqual(c["Jobs aktiviert"], 157); self.assertEqual(c["Läufe erfolgreich (Intervall)"], 159)

    def test_shared_volume(self):
        c, t, _ = self.prtg("shared", "--view", "repos", "--max-repos", "3")
        other = [(1000, 510), (1000, 520), (2000, 810), (5000, 540), (5000, 4000), (1000, 530), (9000, 3000.5), (9000, 3000.6), (100, 0), (100, 0)]
        self.assertEqual(c["Gesamtkapazität"], (1000 + 2000 + 3000 + 7000 + 8000 + sum(o[0] for o in other)) * GB)
        self.assertAlmostEqual(c["Freier Speicher gesamt"] / GB, 490 + 800 + 900 + 1234.5678 + 2222.25 + sum(o[1] for o in other), 3)
        self.assertEqual((c["Kapazität A1"], c["Kapazität A2"] / 2, c["Repositories in Verwendung"]), (1000 * GB, 1000 * GB, 20))   # single values stay
        out = Path(TMP, "shared.html"); self.assertEqual(run("html", "--server", self.host, "--user", "shared", "--password", PW, "--thumbprint", self.thumb, "--lang", "de", "--out", str(out))[0], 0)
        h = out.read_text("utf-8")
        self.assertEqual(h.count("Gleiches Laufwerk wie: "), 10); self.assertIn("Gleiches Laufwerk wie: B4<", h); self.assertIn("Gleiches Laufwerk wie: B2<", h)

    def test_channel_limit(self):
        for view, repos in (("all", 10), ("repos", 14)):
            c, t, _ = self.prtg("manyrepos", "--view", view, "--max-repos", "40", "--admin-checks")
            self.assertEqual(sum(n.startswith("Kapazität ") for n in c), repos); self.assertIn("ohne eigenen Kanal", t)

    def test_views(self):
        self.assertNotIn("Repositories offline", self.prtg("ok", "--view", "jobs")[0]); self.assertNotIn("Jobs laufend", self.prtg("ok", "--view", "repos")[0])

    def test_empty_is_not_ok(self):
        self.assertEqual(self.prtg("empty")[0]["Status"], 1)

    def test_old_versions(self):
        for v, has in ((("1.1-rev0",), False), (("1.2-rev0", "1.1-rev0"), True)):
            s = mock_veeam.start(TMP, versions=v); c, t, e = self.prtg("ok", server="127.0.0.1:%d" % s.server_address[1])
            self.assertIsNone(e); self.assertEqual(c["Status"], 0, t); self.assertEqual("Daten übertragen (Intervall)" in c, has); self.assertNotIn("Proxys offline", c); s.shutdown(); s.server_close()

    def test_errors(self):
        self.assertIn("500", self.prtg("broken")[1]); self.assertEqual(self.prtg("broken")[2], "1")
        t0 = time.time(); r = self.prtg("slow", "--timeout", "5"); self.assertEqual(r[2], "1"); self.assertIn("Zeit", r[1]); self.assertLess(time.time() - t0, 10)
        self.assertEqual(self.prtg("ok", server="127.0.0.1:1")[2], "1")
        n = len(self.s.log)
        rc, out, _ = run("prtg", "--server", self.host, "--user", "ok", "--password", "falsch", "--thumbprint", self.thumb, "--lang", "de")
        self.assertIn("abgelehnt", ET.fromstring(out).findtext("text")); self.assertNotIn(b"falsch", out)
        self.assertEqual(sum("token" in l for l in self.s.log[n:]), 1)  # only one login attempt (account lockout!)
        for a in ([], ["prtg", "--quatsch", "1"], ["prtg", "--interval", "abc", "--server", "x"], ["prtg", "--profile", "fehlt"]):
            rc, out, _ = run(*a, stdin=b""); self.assertEqual((rc, ET.fromstring(out).findtext("error")), (0, "1"))

    def test_tls(self):
        for extra in ([], ["--thumbprint", "0" * 64]):
            n = len(self.s.log)
            rc, out, _ = run("prtg", "--server", self.host, "--user", "ok", "--password", PW, *extra)
            self.assertIn(self.thumb.upper(), ET.fromstring(out).findtext("text")); self.assertEqual(len(self.s.log), n)  # nothing sent

    def test_app_login(self):
        rc, out, _ = run("prtg", "--server", self.host, "--client-id", "urn:veeam:app-1", "--client-secret", "s:e/c=ret", "--thumbprint", self.thumb)
        self.assertIsNone(ET.fromstring(out).find("error"))

    def test_prtg_env(self):
        e = dict(ENV, prtg_host=self.host, prtg_windowsuser="ok", prtg_windowspassword=PW)
        rc, out, _ = run("prtg", "--prtg-env", "--thumbprint", self.thumb, env=e); self.assertIsNone(ET.fromstring(out).find("error"), out)

    def test_setup_profile(self):
        base = ["setup", "--profile", "p1", "--server", self.host, "--user", "viewer", "--password", PW]
        self.assertEqual(run(*base, stdin=b"n\n")[0], 1)
        rc, out, err = run(*base, "--free-warn", "12", stdin=b"j\n"); self.assertEqual(rc, 0, err)
        p = Path(TMP, "profiles", "p1.xml"); txt = p.read_text("utf-8")
        self.assertNotIn("gehe", txt); self.assertIn(self.thumb.upper(), txt); self.assertIn('"free-warn">12<', txt); self.assertIn('"admin-checks">false', txt)
        acl = subprocess.run(["icacls", str(p)], capture_output=True, text=True, errors="replace").stdout
        self.assertEqual(len(re.findall(r":\(F\)", acl)), 3, acl); self.assertNotIn("(I)", acl)
        rc, out, _ = run("prtg", "--profile", "p1"); self.assertIsNone(ET.fromstring(out).find("error"), out)

    def test_english_is_default(self):
        base = ["--server", self.host, "--user", "crit", "--password", PW, "--thumbprint", self.thumb, "--admin-checks"]
        page = Path(TMP, "en.html"); x = ET.fromstring(run("prtg", *base, "--html", str(page))[1])
        ch = [r.findtext("channel") for r in x.findall("result")]
        for n in ("Jobs running", "Jobs failed (interval)", "Data transferred (interval)", "Lowest free space", "Total capacity", "Capacity Extent A"): self.assertIn(n, ch)
        self.assertIn("1 job(s) failed: SQL-Server", x.findtext("text"))
        import html
        german = r"Läufe|Fehler(?!:)|Warnung|Jobs? mit|frei\b|Übertrag|gelesen|Letzte|Stand |Zeitraum|deaktiviert|Lizenz|verfügbar|Dauer|Tage"
        h = html.unescape(page.read_text("utf-8")); self.assertIn('<html lang="en">', h)
        for t in (x.findtext("text"), " ".join(ch), h): self.assertIsNone(re.search(german, t), re.search(german, t))
        self.assertIn(b"Usage:", run("help")[1]); self.assertIn(b"Aufruf:", run("help", "--lang", "de")[1])
        self.assertIn("Credentials", ET.fromstring(run("prtg", "--server", "x")[1]).findtext("text"))
        self.assertIn("Unknown language", ET.fromstring(run("prtg", "--server", "x", "--lang", "fr")[1]).findtext("text"))

    def test_language_in_profile(self):
        base = ["--server", self.host, "--user", "ok", "--password", PW, "--thumbprint", self.thumb]
        names = lambda *a: [r.findtext("channel") for r in ET.fromstring(run("prtg", *a)[1]).findall("result")]
        self.assertEqual(run("setup", "--profile", "de", *base, "--lang", "de")[0], 0); self.assertIn("Jobs laufend", names("--profile", "de"))
        self.assertIn("Jobs running", names("--profile", "de", "--lang", "en"))                      # the switch beats the profile
        # Wizard: language question first, input "de"; with redirected input the password arrives in the console code page
        rc, out, err = run("setup", "--profile", "ask", "--password", PW, "--thumbprint", self.thumb, stdin=b"de\r\n")
        self.assertIn(b"Einrichtung", out); self.assertEqual(rc, 1)
        rc, out, err = run("setup", "--profile", "ask", stdin=b"\r\n"); self.assertIn(b"Setup", out)

    def test_html(self):
        a = ["html", "--server", self.host, "--user", "crit", "--password", PW, "--thumbprint", self.thumb, "--admin-checks", "--lang", "de", "--out", str(Path(TMP, "d.html"))]
        rc, out, err = run(*a); self.assertEqual(rc, 0, err)
        h = Path(TMP, "d.html").read_text("utf-8")
        self.assertIn("&lt;b&gt;VSS&lt;/b&gt;", h); self.assertNotIn("<b>VSS", h); self.assertNotIn("http://", h); self.assertIn("vbr01.demo.local", h)
        a[4] = "broken"; self.assertEqual(run(*a)[0], 1); self.assertIn("Keine Daten", Path(TMP, "d.html").read_text("utf-8"))   # no outdated green page
        rc, out, _ = run("prtg", *a[1:4], "ok", *a[5:-2], "--html", str(Path(TMP, "e.html"))); self.assertTrue(Path(TMP, "e.html").exists())


if __name__ == "__main__": unittest.main(verbosity=1)
