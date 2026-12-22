"""Simulated Veeam REST server (for tests/demos only). The user name selects the scenario: ok, crit, viewer, busy, empty, broken, slow, manyrepos, shared."""
import http.server, json, random, ssl, subprocess, sys, threading, time, urllib.parse, uuid
from datetime import datetime, timedelta, timezone
from pathlib import Path

TZ = timezone(timedelta(hours=2))
U = lambda n: str(uuid.uuid5(uuid.NAMESPACE_DNS, n))
NOW = datetime.now(TZ)
GB = 1024 ** 3


def iso(t): return t.isoformat()


def world(sc):
    rnd = random.Random(7)
    names = ["VM Produktion", "VM Entwicklung", "SQL-Server", "Fileserver Köln", "Exchange", "Linux Agents", "Backup Copy Offsite", "Replikation DR"]
    if sc == "busy": names += [f"Job {i:03}" for i in range(150)]
    if sc == "empty": names = []
    jobs, sess, tasks = [], [], []

    def run(job, name, typ, start, minutes, result, msg="Success", size=0):
        sid = U(f"{name}{start}{result}")
        sess.append(dict(id=sid, name=name, jobId=job, sessionType=typ, creationTime=iso(start), endTime=iso(start + timedelta(minutes=minutes)),
                         state="Stopped", progressPercent=100, result=dict(result=result, message=msg, isCanceled=False), usn=1))
        for k in range(2):   # task times without time zone, as in the example of the Veeam specification
            tasks.append(dict(id=U(sid + str(k)), type="Backup", sessionId=sid, sessionType=typ, name=f"vm{k}", creationTime=start.replace(tzinfo=None).isoformat(),
                              endTime=None, state="Stopped", progress=dict(transferredSize=size // 2, readSize=size, processedSize=size * 4, duration="00:10:00")))
        return sid

    for i, n in enumerate(names):
        jid = U(n); last = "Success"; start = NOW - timedelta(hours=1 + i % 20, minutes=10)
        for d in range(0, 3):
            run(jid, n, "BackupJob", start - timedelta(days=d), 25, "Success", size=(i % 8 + 1) * 10 * GB)
        status = "Inactive"
        if sc == "crit" and n == "SQL-Server":
            run(jid, n, "BackupJob", NOW - timedelta(minutes=30), 5, "Failed", "Fehler: <b>VSS</b> & Snapshot #42 fehlgeschlagen"); last = "Failed"
        if sc == "crit" and n == "Exchange":  # failed, then retried successfully
            run(jid, n, "BackupJob", start - timedelta(hours=2), 5, "Failed", "Netzwerkfehler")
        if sc == "crit" and n == "VM Entwicklung":
            run(jid, n, "BackupJob", NOW - timedelta(minutes=40), 5, "Warning", "Wenig Speicherplatz auf Datastore"); last = "Warning"
        if n == "Replikation DR": status = "Disabled"
        if n == "Backup Copy Offsite": status, last = "Running", "None"
        jobs.append(dict(id=jid, name=n, type="VSphereBackup", description="", status=status, lastResult=last, workload="Vm", objectsCount=2, lastRun=iso(start),
                         nextRun=iso(start + timedelta(days=1)), repositoryId=U("sobr") if i % 3 == 0 else U("repo1"), repositoryName="Repo", progressPercent=42, highPriority=False))
    if names:
        # Very long run: started before the 24 h window, ended within it
        run(U("agent"), "Agent Policy Notebooks", "AgentBackup", NOW - timedelta(hours=30), 28 * 60, "Success", size=5 * GB)
        run(U("restore"), "Restore Test", "RestoreVm", NOW - timedelta(hours=3), 5, "Failed", "zählt nicht als Job")
        # still running, end time is an "empty" value
        sess.append(dict(id=U("run"), name="Backup Copy Offsite", jobId=U("Backup Copy Offsite"), sessionType="BackupJob", creationTime=iso(NOW - timedelta(minutes=5)),
                         endTime="1900-01-01T00:00:00+01:00", state="Working", result=dict(result="None"), usn=1))
    run(U("cfg"), "Backup Configuration Job", "ConfigurationBackup", NOW - timedelta(hours=10 if sc != "crit" else 200), 2, "Success")

    def repo(i, n, typ, cap, free, used, online=True, sobr=False, old=False, host="bkp-host01", path="E:\\Backup"):
        r = dict(id=U(i), name=n, type=typ, description="", hostName=host, path=path, capacityGB=cap, freeGB=free, usedSpaceGB=used, isOnline=online, isOutOfDate=old)
        if sobr: r["scaleOutRepositoryDetails"] = dict(membership="SOBR Hauptstandort", scaleOutRepositoryId=U("sobr"), extentType="Performance")
        return r
    crit = sc == "crit"
    repos = [repo("repo1", "Hauptrepository", "WinLocal", 20480.0, 2.9 * 1024 if crit else 7680.5, 12000.0), repo("e1", "Extent A", "LinuxHardened", 40960, 1200 if crit else 21000, 25000, sobr=True, old=True, host="bkp-lnx01", path="/mnt/veeam/backup"),
             repo("e2", "Extent B", "LinuxHardened", 40960, 19000, 22000, sobr=True, host="bkp-lnx02", path="/mnt/veeam/backup"), repo("sobr", "SOBR Hauptstandort", "ExtendableRepository", 81920, 40000, 47000),
             repo("s3", "Wasabi Offsite", "WasabiCloud", 0, 0, 9000), repo("nas", "NAS Außenstelle", "Smb", 8192, 3000, 4000, online=not crit, path="\\\\nas01\\backup"),
             repo("def", "Default Backup Repository", "WinLocal", 99.4, 1.4, 0, path="C:\\Backup")]
    if sc == "manyrepos": repos += [repo(f"r{i}", f"Repo {i:02}", "WinLocal", 1000, 500, 400, path=f"/mnt/disk{i}/backup") for i in range(30)]
    if sc == "shared":   # pairs (a, b) that share a volume, followed by pairs (x, y) that look similar but do not
        repos = [repo("a1", "A1", "WinLocal", 1000, 500, 1, path="D:\\Backup1"), repo("b1", "B1", "WinLocal", 1000, 490, 1, host="BKP-HOST01", path="d:\\Backup2\\"),
                 repo("a2", "A2", "LinuxLocal", 2000, 800, 1, host="lnx", path="/mnt/data/a"), repo("b2", "B2", "LinuxLocal", 2000, 800, 1, host="lnx", path="/mnt/data/b"),
                 repo("a3", "A3", "Smb", 3000, 900, 1, host="gw1", path="\\\\nas\\share\\a"), repo("b3", "B3", "Smb", 3000, 900, 1, host="gw2", path="\\\\nas\\share\\b"),
                 repo("x1", "Other drive", "WinLocal", 1000, 510, 1, path="E:\\Backup1"), repo("x2", "Other server", "WinLocal", 1000, 520, 1, host="srv2", path="D:\\Backup1"),
                 repo("x3", "Other disk", "LinuxLocal", 2000, 810, 1, host="lnx", path="/mnt/data2/a"), repo("x4", "Mounted disk", "WinLocal", 5000, 540, 1, path="D:\\Mount\\1"),
                 repo("x5", "Mounted disk 2", "WinLocal", 5000, 4000, 1, path="D:\\Mount\\2"), repo("x6", "No path", "WinLocal", 1000, 530, 1, path=None),
                 repo("a4", "A4", "Nfs", 7000, 1234.5678, 1, host="gw1", path="nas1:/export/a"), repo("b4", "B4", "Nfs", 7000, 1234.5678, 1, host="gw2", path="nas-alias:/other/b"),
                 repo("a5", "A5", "Nfs", 8000, 2222.25, 1, path="nas2:/a"), repo("b5", "B5", "Nfs", 7500, 2222.25, 1, path="nas2:/b"),   # same pool, sizes reported per export
                 repo("x8", "Similar NFS 1", "Nfs", 9000, 3000.5, 1, path="nas3:/a"), repo("x9", "Similar NFS 2", "Nfs", 9000, 3000.6, 1, path="nas3:/b"),
                 repo("y1", "Full 1", "Nfs", 100, 0, 1, path="nas4:/a"), repo("y2", "Full 2", "Nfs", 100, 0, 1, path="nas5:/b"),
                 repo("x7", "Unused", "WinLocal", 1000, 100, 0, path="D:\\Backup3")]
    proxies = [dict(id=U("p1"), name="VMware Backup Proxy", type="ViProxy", hostName="This server", isDisabled=False, isOnline=True, isOutOfDate=False),
               dict(id=U("p2"), name="Proxy 02", type="ViProxy", hostName="prx02", isDisabled=False, isOnline=not crit, isOutOfDate=False),
               dict(id=U("p3"), name="Proxy alt", type="ViProxy", hostName="prx03", isDisabled=True, isOnline=False, isOutOfDate=True)]
    mal = [dict(id=U("m1"), type="EncryptedData", state="Created", severity="Suspicious", detectionTimeUtc=iso(NOW)), dict(id=U("m2"), type="YaraScan", state="FalsePositive", severity="Infected", detectionTimeUtc=iso(NOW))] if crit else []
    return dict(jobs=jobs, sessions=sess, tasks=tasks, repos=repos, proxies=proxies, malware=mal)


class H(http.server.BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    server_version = "Mock"
    log_message = lambda *a: None

    def out(self, code, o):
        b = json.dumps(o).encode()
        self.send_response(code); self.send_header("Content-Type", "application/json"); self.send_header("Content-Length", str(len(b))); self.end_headers(); self.wfile.write(b)

    def err(self, code, m): self.out(code, dict(errorCode="X", message=m, resourceId=""))

    def version_ok(self):
        v = self.headers.get("x-api-version", "")
        if v in self.server.versions: return True
        self.err(400, "Unsupported API version"); return False

    def do_POST(self):
        body = self.rfile.read(int(self.headers.get("Content-Length", 0))).decode()
        self.server.log.append("POST " + self.path)
        if not self.version_ok(): return
        if self.path == "/api/oauth2/token":
            q = dict(urllib.parse.parse_qsl(body))
            if q.get("grant_type") == "client_credentials":
                import base64
                i, s = map(urllib.parse.unquote, base64.b64decode(self.headers["Authorization"][6:]).decode().split(":"))
                user = "ok" if (i, s) == ("urn:veeam:app-1", "s:e/c=ret") else None
            else: user = q.get("username") if q.get("password") == "gehe&im+ä" else None
            if not user: return self.err(401, "Authorization failed")
            t = uuid.uuid4().hex; self.server.tokens[t] = user
            return self.out(200, dict(access_token=t, token_type="bearer", refresh_token="r", expires_in=900))
        if self.path == "/api/oauth2/logout":
            self.server.tokens.pop(self.headers.get("Authorization", "")[7:], None); return self.out(200, {})
        self.err(404, "no")

    def do_GET(self):
        self.server.log.append("GET " + self.path)
        if not self.version_ok(): return
        u = urllib.parse.urlparse(self.path); q = dict(urllib.parse.parse_qsl(u.query)); p = u.path.replace("/api/v1", "", 1)
        if p == "/serverTime": return self.out(200, dict(serverTime=iso(NOW)))
        sc = self.server.tokens.get(self.headers.get("Authorization", "")[7:])
        if not sc: return self.err(401, "Unauthorized")
        if sc == "slow": time.sleep(8)
        if sc == "broken" and p == "/backupInfrastructure/repositories/states": return self.err(500, "Datenbankfehler")
        w = self.server.worlds.setdefault(sc, world(sc))
        when = lambda k: datetime.fromisoformat(q[k].replace("Z", "+00:00"))
        v = self.headers["x-api-version"]
        if p in ("/license", "/serverInfo"):
            if sc == "viewer": return self.err(403, "Access denied")
            if p == "/serverInfo": return self.out(200, dict(name="vbr01.demo.local", buildVersion="13.0.1.180"))
            return self.out(200, dict(status="Valid", edition="EnterprisePlus", type="Subscription", expirationDate=iso(NOW + timedelta(days=20 if sc == "crit" else 200, hours=12)),
                                      instanceLicenseSummary=dict(licensedInstancesNumber=100.0, usedInstancesNumber=64.0)))
        if p == "/jobs/states": d = w["jobs"]
        elif p == "/sessions":
            d = w["sessions"]
            if "endedAfterFilter" in q: d = [s for s in d if datetime.fromisoformat(s["endTime"]) > when("endedAfterFilter")]
            if "typeFilter" in q: d = [s for s in d if s["sessionType"] == q["typeFilter"]]
            if "resultFilter" in q: d = [s for s in d if s["result"]["result"] == q["resultFilter"]]
            d = sorted(d, key=lambda s: datetime.fromisoformat(s["endTime"]), reverse=q.get("orderAsc") == "false")
        elif p == "/taskSessions" and v >= "1.2":
            d = [t for t in w["tasks"] if datetime.fromisoformat(t["creationTime"]).replace(tzinfo=TZ) > when("createdAfterFilter")]
        elif p == "/backupInfrastructure/repositories/states":
            d = w["repos"]
            if v < "1.2": d = [{k: x for k, x in r.items() if k not in ("isOnline", "isOutOfDate", "scaleOutRepositoryDetails")} for r in d if r["type"] != "ExtendableRepository"]
        elif p == "/backupInfrastructure/proxies/states" and v >= "1.3": d = w["proxies"]
        elif p == "/malwareDetection/events" and v > "1.1-rev0":
            if sc == "viewer": return self.err(403, "Access denied")
            d = w["malware"]
        else: return self.err(404, "Not found")
        skip, limit = int(q.get("skip", 0)), min(int(q.get("limit", 200)), 100)   # the server caps the page size below the requested limit
        page = d[skip:skip + limit]
        self.out(200, dict(data=page, pagination=dict(total=len(d), count=len(page), skip=skip, limit=limit)))


class Server(http.server.ThreadingHTTPServer):
    daemon_threads = True
    def handle_error(self, *a): pass   # rejected TLS connections are part of the tests


def start(tmp, port=0, versions=("1.3-rev1", "1.3-rev0", "1.2-rev1", "1.2-rev0", "1.1-rev2", "1.1-rev1", "1.1-rev0")):
    crt, key = Path(tmp, "c.pem"), Path(tmp, "k.pem")
    if not crt.exists():
        subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "30", "-subj", "/CN=Veeam Backup Server Certificate", "-keyout", str(key), "-out", str(crt)], check=True, capture_output=True)
    s = Server(("127.0.0.1", port), H)
    s.versions, s.tokens, s.worlds, s.log = set(versions), {}, {}, []
    ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER); ctx.load_cert_chain(crt, key)
    s.socket = ctx.wrap_socket(s.socket, server_side=True, do_handshake_on_connect=False)
    threading.Thread(target=s.serve_forever, daemon=True).start()
    return s


if __name__ == "__main__":
    import tempfile
    s = start(tempfile.mkdtemp(), int(sys.argv[1]) if len(sys.argv) > 1 else 9419)
    print("Mock running at https://127.0.0.1:%d (user = scenario, password see source)" % s.server_address[1], flush=True)
    threading.Event().wait()
