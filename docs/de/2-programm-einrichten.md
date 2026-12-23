# Schritt 2: Programm einrichten

[English](../2-set-up-program.md) · **Deutsch**

**Wo?** Auf dem Rechner, der später abfragt. Für PRTG ist das der **Probe-Rechner**: meist der PRTG-Server selbst, bei einer
Remote-Probe deren Rechner. Profile lassen sich nicht auf andere Rechner kopieren.

Benötigt wird Windows 10/11 oder Windows Server 2016 und neuer mit .NET Framework 4.7.2 oder neuer (auf aktuellen Systemen vorhanden). Sonst muss nichts installiert werden.

## 2.1 Dateien bereitstellen

1. `VeeamRestMonitor.exe` und `VeeamRestMonitor.exe.config` in einen Ordner kopieren.
   Du findest sie in `VeeamRestMonitor.zip` der [neuesten Version](https://github.com/joerg-hermanns/Veeam-REST-Monitoring/releases/latest) (vorher entpacken) oder nach dem [Selbstbau](../../README.de.md#selbst-bauen) im Ordner `dist`.
   - Für PRTG gleich hierhin: `C:\Program Files (x86)\PRTG Network Monitor\Custom Sensors\EXEXML`
   - Nur für das Dashboard: beliebig, z. B. `C:\Tools\VeeamRestMonitor`
2. Aus dem Internet geladene Dateien blockiert Windows eventuell. Rechtsklick auf die EXE → **Eigenschaften** → unten **Zulassen** anhaken → **OK**.

### Falls der Virenscanner das Programm blockiert

Das Programm ist nicht digital signiert. Du kannst es mit **deinem eigenen Zertifikat** signieren und dieses dann im Virenscanner zulassen. So vertraust du nur deiner eigenen CA. Am besten auf einem Administrator-Rechner, in der PowerShell im entpackten Ordner:

1. **Zertifikat besorgen** (einmalig):
   - *Mit Firmen-CA (Active Directory-Zertifikatdienste):* ein Zertifikat aus der Vorlage „Codesignatur“ anfordern, z. B. in `certmgr.msc` unter *Eigene Zertifikate → Alle Aufgaben → Neues Zertifikat anfordern*.
   - *Ohne CA:* Dieses Skript erzeugt dir eine kleine CA und ein Signaturzertifikat, 10 Jahre gültig:

     ```powershell
     powershell -ExecutionPolicy Bypass -File .\tools\new-signing-certificate.ps1 -Name "Meine Firma"
     ```
2. **Programm signieren:**

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\tools\sign.ps1
   ```

   Das Skript findet das Zertifikat selbst. Gibt es mehrere, wählst du mit `-Thumbprint` eines aus; für eine PFX-Datei nimmst du `-PfxFile`. Ohne Internetzugang ergänzt du `-TimestampServer ''`; die Signatur läuft dann zusammen mit dem Zertifikat ab.
   **Zertifikat auf einem YubiKey:** `sign.ps1` findet es, sobald Windows es in `certmgr.msc` unter *Eigene Zertifikate → Zertifikate* anzeigt. Dafür brauchst du den [YubiKey Smart Card Minidriver](https://www.yubico.com/support/download/smart-card-drivers-tools/). Slot 9C (*Digitale Signatur*) verlangt normalerweise bei jeder Signatur die PIN. Solche Schlüssel unterstützt der Treiber ab Firmware 5.2.7, aber erst, wenn du das einmal als Administrator einschaltest:

   ```powershell
   reg add HKLM\SOFTWARE\Yubico\ykmd /v SupportAlwaysPin /t REG_DWORD /d 1 /f
   ```

   Danach Windows neu starten, den YubiKey neu einstecken und einige Sekunden warten. Starte `sign.ps1` unter deinem eigenen Konto, nicht in einem Fenster, das als anderer Benutzer läuft.
3. **Im Virenscanner zulassen:** das Signaturzertifikat oder seinen Fingerabdruck als vertrauenswürdigen Herausgeber eintragen. `new-signing-certificate.ps1` legt es unter `certificates\Signing.cer` ab.
4. **CA in Windows bekannt machen:** Einer Firmen-CA vertrauen die Rechner der Domäne bereits. `certificates\CA.cer` verteilst du per Gruppenrichtlinie unter *Computerkonfiguration → Richtlinien → Windows-Einstellungen → Sicherheitseinstellungen → Richtlinien für öffentliche Schlüssel → Vertrauenswürdige Stammzertifizierungsstellen* oder auf einem einzelnen Rechner als Administrator:

   ```powershell
   Import-Certificate -FilePath .\certificates\CA.cer -CertStoreLocation Cert:\LocalMachine\Root
   ```
5. Die signierte EXE an ihren Zielort kopieren.

**Nach jedem Update** nur Schritt 2 wiederholen: die neue EXE mit demselben Zertifikat signieren. Wer den Signaturschlüssel benutzen kann, kann Programme signieren, denen dein Virenscanner vertraut. Schütze deshalb das Konto, unter dem er gespeichert ist.

Blockiert der Scanner die EXE schon beim Entpacken oder Signieren, gib sie vorübergehend über ihren SHA-256-Wert frei (`Get-FileHash .\VeeamRestMonitor.exe`). Durch das Signieren ändert sich dieser Wert.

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

Die erste Frage legt die Sprache fest. Standard ist Englisch; mit `de` läuft alles Weitere auf Deutsch, auch Dashboard und PRTG-Kanäle. So sieht das aus:

```text
Language / Sprache (en/de) [en]: de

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

## 2.5 Sprache später ändern

`setup` erneut ausführen und bei der Sprachfrage anders antworten. Profile, die mit der ersten, rein deutschen Fassung angelegt wurden, bleiben auf Deutsch.

> **Achtung bei bestehenden PRTG-Sensoren:** Die Kanalnamen hängen von der Sprache ab. Nach einem Wechsel legt PRTG neue Kanäle an, und die alten
> bleiben ohne neue Werte stehen. Lege die Sprache deshalb vor dem Anlegen des Sensors fest oder lege den Sensor danach neu an.

## Wo liegt mein Kennwort?

Unter `C:\ProgramData\VeeamRestMonitor\profiles\<name>.xml`, mit der Windows-Datenschutzfunktion DPAPI verschlüsselt und an diesen Rechner gebunden.
Lesen dürfen die Datei nur SYSTEM (unter diesem Konto läuft die PRTG-Probe), Administratoren und das Konto, das die Einrichtung ausgeführt hat.
Wer auf dem Rechner Administrator ist, kann das Kennwort prinzipiell entschlüsseln – ein Grund mehr für das reine Lesekonto.

➡️ Weiter mit [Schritt 3a: PRTG-Sensor](3a-prtg-sensor.md) oder [Schritt 3b: HTML-Dashboard](3b-dashboard.md)
