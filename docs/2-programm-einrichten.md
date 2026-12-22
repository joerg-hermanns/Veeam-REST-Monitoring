# Schritt 2: Programm einrichten

**Wo?** Auf dem Rechner, der später abfragt. Für PRTG ist das der **Probe-Rechner**: meist der PRTG-Server selbst, bei einer
Remote-Probe deren Rechner. Profile lassen sich nicht auf andere Rechner kopieren.

Benötigt wird Windows 10/11 oder Windows Server 2016 und neuer mit .NET Framework 4.7.2 oder neuer (auf aktuellen Systemen vorhanden). Sonst muss nichts installiert werden.

## 2.1 Dateien bereitstellen

1. `VeeamRestMonitor.exe` und `VeeamRestMonitor.exe.config` in einen Ordner kopieren.
   Die Dateien stammen aus dem Paket unter *Releases*, falls vorhanden, oder nach dem [Selbstbau](../README.md#selbst-bauen) aus dem Ordner `dist`.
   - Für PRTG gleich hierhin: `C:\Program Files (x86)\PRTG Network Monitor\Custom Sensors\EXEXML`
   - Nur für das Dashboard: beliebig, z. B. `C:\Tools\VeeamRestMonitor`
2. Aus dem Internet geladene Dateien blockiert Windows eventuell. Rechtsklick auf die EXE → **Eigenschaften** → unten **Zulassen** anhaken → **OK**.

## 2.2 Einrichtung starten

1. Startmenü → „PowerShell“ eintippen → **Als Administrator ausführen**.
2. In den Ordner wechseln, zum Beispiel:

   ```powershell
   cd "C:\Program Files (x86)\PRTG Network Monitor\Custom Sensors\EXEXML"
   ```
3. Assistent starten:

   ```powershell
   .\VeeamRestMonitor.exe setup
   ```

So sieht das aus:

```text
=== Veeam REST Monitor - Einrichtung ===
Veeam-Server (Name oder IP, ggf. :Port): veeam01
Benutzer (z. B. DOMAIN\svc-prtg-veeam): FIRMA\svc-veeam-monitor
Kennwort: ************

[1/3] Verbindung und Zertifikat prüfen ...
Der Server verwendet ein Zertifikat, dem Windows nicht vertraut (bei Veeam der Normalfall: selbstsigniert).
  SHA-256:  5D0A…
Diesem Zertifikat vertrauen? Künftig wird nur noch genau dieses akzeptiert (j/n) [n]: j
      OK, API 1.3-rev1
[2/3] Anmelden und Daten lesen ...
      OK, 24 Jobs, 5 Repositories
Auswertungsintervall (z. B. 24h, 7d) [24h]:
[3/3] Profil speichern ...
```

**Zum Zertifikat:** Veeam installiert ein selbstsigniertes Zertifikat, daher ist die Rückfrage normal. Den Fingerabdruck kannst du
gegenprüfen, indem du auf dem Backup-Server selbst `https://localhost:9419` im Browser öffnest und dort das Zertifikat ansiehst.
Dein Kennwort wird erst **nach** deiner Zustimmung übertragen. Wird das Zertifikat später erneuert, meldet der Sensor das; führe dann `setup` erneut aus.

## 2.3 Testen

```powershell
.\VeeamRestMonitor.exe test
```

Mehrere Veeam-Server? Lege pro Server ein Profil an, z. B. `setup --profile filiale`, und gib später überall `--profile filiale` an.

## 2.4 Schwellwerte dauerhaft ändern

Optionen, die du bei `setup` angibst, werden im Profil gespeichert. Beispiel: Warnung unter 20 %, Fehler unter 10 % freiem Speicher, Auswertung über 7 Tage:

```powershell
.\VeeamRestMonitor.exe setup --free-warn 20 --free-crit 10 --interval 7d
```

Dabei werden alle Werte des Profils neu geschrieben; gib also alle Abweichungen vom Standard gemeinsam an. Alternativ hängst du die Optionen
an den einzelnen Aufruf bzw. in PRTG an die Parameter an. Alle Optionen: [Metriken und Optionen](4-metriken-und-optionen.md).

## Wo liegt mein Kennwort?

Unter `C:\ProgramData\VeeamRestMonitor\profiles\<name>.xml`, mit der Windows-Datenschutzfunktion DPAPI verschlüsselt und an diesen Rechner gebunden.
Lesen dürfen die Datei nur SYSTEM (unter diesem Konto läuft die PRTG-Probe), Administratoren und das Konto, das die Einrichtung ausgeführt hat.
Wer auf dem Rechner Administrator ist, kann das Kennwort prinzipiell entschlüsseln – ein Grund mehr für das reine Lesekonto.

➡️ Weiter mit [Schritt 3a: PRTG-Sensor](3a-prtg-sensor.md) oder [Schritt 3b: HTML-Dashboard](3b-dashboard.md)
