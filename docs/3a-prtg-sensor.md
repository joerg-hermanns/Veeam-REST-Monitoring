# Schritt 3a: Sensor in PRTG anlegen

Voraussetzung: [Schritt 1](1-veeam-einrichten.md) und [Schritt 2](2-programm-einrichten.md) sind erledigt, und die EXE liegt auf dem Probe-Rechner in
`…\PRTG Network Monitor\Custom Sensors\EXEXML`. Bei einem PRTG-Cluster muss sie auf jedem Knoten liegen und dort eingerichtet sein.
PRTG Hosted Monitor kann den Sensor nur über eine eigene Remote-Probe ausführen.

> Die Beschriftungen sind hier in Englisch wie im PRTG-Handbuch angegeben, dahinter sinngemäß auf Deutsch.

## 3.1 Sensor hinzufügen

1. In PRTG das Gerät deines Veeam-Servers öffnen (oder mit **Add Device / Gerät hinzufügen** anlegen).
2. **Add Sensor / Sensor hinzufügen** → nach **EXE/Script Advanced** (Programm/Skript, Erweitert) suchen und auswählen.
   Nicht den einfachen Typ „EXE/Script“ nehmen, der versteht nur einen einzelnen Wert.
3. Einstellungen:

| Feld | Wert |
|---|---|
| Sensor Name | `Veeam Backup` |
| EXE/Script | `VeeamRestMonitor.exe` |
| Parameters | `prtg --profile "default"` |
| Environment | Standard belassen |
| Security Context | Standard belassen (Konto des Probe-Dienstes) |
| Mutex Name | leer; bei mehreren Veeam-Sensoren überall `veeam`, dann laufen sie nacheinander |
| Timeout (Sec.) | `60` |
| Scanning Interval | **15 Minuten** (Vererbung ausschalten) |

4. Mit **Create / Anlegen** bestätigen. Nach dem ersten Scan erscheinen die Kanäle.

## 3.2 Auf einen Blick

Der Kanal **Status** fasst alles zusammen:

| Wert | Sensor | Bedeutung |
|:---:|---|---|
| 0 | 🟢 Up | Alles in Ordnung |
| 1 | 🟡 Warning | Sollte man sich ansehen, z. B. Speicher wird knapp |
| 2 | 🔴 Down | Handlungsbedarf, z. B. Job fehlgeschlagen |

Der Meldungstext des Sensors nennt die Ursachen, etwa: *„1 Job(s) fehlgeschlagen: SQL-Server; Repository Extent A nur noch 2,9 % frei“*.
Ist der Veeam-Server nicht erreichbar, geht der Sensor mit der Fehlerursache auf Down.

**Tipp:** Klicke beim Kanal *Status* (oder *Niedrigster freier Speicher*) auf die Stecknadel, um ihn zum Primärkanal zu machen.

**Eigene Grenzwerte:** Alle Schwellen wertet das Programm aus, sie werden über Optionen eingestellt. Das hat einen Grund: PRTG übernimmt Grenzwerte
aus einem Skript nur beim allerersten Scan. Zusätzliche Grenzwerte kannst du in PRTG jederzeit pro Kanal setzen.

## 3.3 Optional: „OK / Warnung / Fehler“ statt 0 / 1 / 2

1. `prtg\lookups\veeamrestmonitor.status.ovl` auf den **PRTG-Core-Server** nach `…\PRTG Network Monitor\lookups\custom` kopieren.
2. In PRTG: **Setup → System Administration → Administrative Tools → Load Lookups and File Lists**.
3. Den Sensor **neu anlegen**, diesmal mit den Parametern `prtg --profile "default" --lookups`.

## 3.4 Varianten

| Ziel | Parameters |
|---|---|
| Wochenbetrachtung | `prtg --profile "default" --interval 7d` |
| Zusätzlich HTML-Dashboard schreiben (eine Abfrage für beides) | `prtg --profile "default" --html "C:\inetpub\wwwroot\veeam.html"` |
| Getrennte Sensoren für Jobs und Speicher | `prtg --profile "default" --view jobs` und `… --view repos` |
| Viele Repositories (PRTG erlaubt offiziell 50 Kanäle) | `prtg --profile "default" --view repos --max-repos 20` |
| Testjobs ausnehmen | `prtg --profile "default" --exclude-jobs "Test*,Lab*"` |

**Ohne Profil, mit Zugangsdaten aus PRTG:** Windows-Zugangsdaten am Gerät hinterlegen, *Environment* auf **Set placeholders as environment values**
stellen und als Parameter `prtg --prtg-env --thumbprint <SHA-256>` eintragen. Das Profil ist die sicherere Wahl: PRTG selbst weist darauf hin, dass
dabei Kennwörter in Umgebungsvariablen stehen und Parameter im Sensor-Protokoll landen. Schreibe deshalb nie ein Kennwort direkt in die Parameter.

## 3.5 Last auf dem Monitoring-Server

- Kompiliertes Programm statt PowerShell-Skript: auf einem Entwicklungsrechner gegen einen Testserver gemessen rund 0,16 s Laufzeit und 0,15 s CPU-Zeit pro Scan, dann beendet es sich.
  Real kommt die Antwortzeit deines Veeam-Servers hinzu; `test` zeigt sie an.
- Etwa 9 HTTPS-Anfragen pro Scan über eine wiederverwendete Verbindung; gefiltert wird auf dem Veeam-Server.
- Ein Scan alle 15 Minuten reicht für Backups völlig. Lange Intervalle wie `30d` lesen mehr Daten – dafür besser einen eigenen, stündlichen Sensor anlegen.
- Hartes Zeitlimit (50 s), damit nie Prozesse hängen bleiben.

## 3.6 Fehlersuche

| Meldung | Lösung |
|---|---|
| Profil … nicht gefunden oder nicht lesbar | `setup` auf **diesem Probe-Rechner** ausführen. Läuft der Sensor unter anderen Windows-Zugangsdaten, braucht dieses Konto Leserechte auf die Profildatei |
| Anmeldung an Veeam abgelehnt | Kennwort und Rolle prüfen; bei MFA das Konto als Dienstkonto markieren (Schritt 1.5). Sensor bis dahin **pausieren**, damit das Konto nicht durch wiederholte Fehlversuche gesperrt wird |
| Zertifikat hat sich geändert | Wurde es absichtlich erneuert? Dann `setup` erneut ausführen. Sonst der Ursache nachgehen |
| Keine Verbindung | Schritt 1.2 auf dem Probe-Rechner wiederholen |
| Zeitüberschreitung | `--timeout 110` anhängen und im Sensor den Timeout auf 120 setzen |
| Kanal „Daten übertragen“ fehlt | Benötigt Veeam 12.3 oder neuer |
| Umfangreichere Diagnose | Sensor → Einstellungen → **Result Handling** auf Speichern stellen; Ergebnis liegt unter `C:\ProgramData\Paessler\PRTG Network Monitor\Logs\sensors` |

Den Sensoraufruf kannst du auch von Hand ausführen und dir das XML ansehen:

```powershell
.\VeeamRestMonitor.exe prtg --profile "default"
```
