# Veeam-REST-Monitoring

[English](README.md) · **Deutsch**

> [!WARNING]
> **Hobbyprojekt – Nutzung auf eigenes Risiko, kein Support.**
> Dies ist ein privates Hobbyprojekt. Wer es installiert, betreibt oder forkt, tut das **ganz auf eigenes Risiko**.
> Es gibt **keine Gewährleistung und keinen Support**: Ich kann und werde keine Fragen beantworten, nicht bei der Installation helfen und Fehler nicht auf Anfrage beheben.
> Das Programm liest nur aus Veeam, kann aber Fehler enthalten und ein Problem übersehen. Verlass dich nicht allein darauf:
> Behalte Veeam selbst im Blick und teste regelmäßig, ob sich deine Backups wiederherstellen lassen.
>
> **Echte Sicherheitslücke gefunden?** Über einen Hinweis bin ich sehr dankbar – bitte vertraulich über
> *Security → Report a vulnerability* auf GitHub melden (siehe [SECURITY.de.md](SECURITY.de.md)), nicht als öffentliches Issue.

Überwacht **Veeam Backup & Replication 12 und 13** über die REST API – als eigenständiges **HTML-Dashboard** und als **PRTG-Sensor**. Eine einzige kleine EXE, keine Installation, nur lesender Zugriff.

![Dashboard mit Demodaten](docs/de/dashboard.png)

## Was wird überwacht?

- **Jobs:** aktiv, laufend, deaktiviert, fehlerhaft im Intervall, weiterhin fehlerhaft, mit Warnung
- **Datenmenge:** im Intervall übertragen und gelesen
- **Repositories:** in Verwendung, offline, freier Speicher und Kapazität, gesamt und je Repository
- **Zusätzlich:** Zeit seit dem letzten erfolgreichen Backup (erkennt, wenn *gar nichts* mehr läuft), Proxys, Alter der Konfigurationssicherung, Malware-Ereignisse, Lizenzlaufzeit

Das Auswertungsintervall ist frei wählbar (`90m`, `24h`, `7d` …), ebenso alle Schwellwerte.

**[Neueste Version herunterladen](https://github.com/joerg-hermanns/Veeam-REST-Monitoring/releases/latest)**

## In drei Schritten

1. [Lesekonto in Veeam einrichten](docs/de/1-veeam-einrichten.md)
2. [Programm einrichten](docs/de/2-programm-einrichten.md) – ein Assistent führt durch alles
3. [PRTG-Sensor anlegen](docs/de/3a-prtg-sensor.md) und/oder [HTML-Dashboard nutzen](docs/de/3b-dashboard.md)

Nachschlagen: [Metriken, Schwellwerte und Optionen](docs/de/4-metriken-und-optionen.md)

```powershell
.\VeeamRestMonitor.exe setup
```

## Sprache

Das Programm arbeitet standardmäßig auf **Englisch**. Deutsch wählst du im Einrichtungsassistenten (erste Frage) oder mit `--lang de`:

```powershell
.\VeeamRestMonitor.exe setup --lang de
```

Die Auswahl wird im Profil gespeichert und gilt für Dashboard, PRTG-Sensor und Meldungen. `--lang` am einzelnen Aufruf hat Vorrang.

## Eigenschaften

- **Sparsam:** kompiliertes Programm, etwa 9 Anfragen je Scan, beendet sich sofort wieder
- **Sicher:** Rolle *Backup Viewer* genügt, Kennwort per DPAPI verschlüsselt, Zertifikat wird fest hinterlegt statt die Prüfung abzuschalten
- **Ehrlich:** Fehlende oder unvollständige Daten werden gemeldet und nie als „OK“ dargestellt

## Selbst bauen

Es genügt Windows; verwendet wird der im .NET Framework enthaltene C#-Compiler.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Die Tests laufen gegen einen simulierten Veeam-Server (benötigt Python 3.11+ und `openssl` im Pfad):

```powershell
python tests/run_tests.py
```

## Hintergrund

Entwickelt anhand der offiziellen [OpenAPI-Spezifikationen](https://helpcenter.veeam.com/references/vbr/13/rest/) (1.1-rev0 bis 1.3-rev3), an einem echten Veeam-Server im Einsatz und durch automatische Tests abgesichert.

Kein offizielles Produkt von Veeam oder Paessler. Die Produktnamen sind Marken ihrer Inhaber.
