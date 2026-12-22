# Sicherheit

[English](SECURITY.md) · **Deutsch**

Veeam-REST-Monitoring ist ein privates Hobbyprojekt ohne Support und ohne Gewährleistung (siehe den Hinweis oben im
[README](README.de.md)). Fragen zur Installation oder Nutzung werden nicht beantwortet.

## Sicherheitslücken melden

Hinweise auf **echte Sicherheitslücken** sind sehr willkommen – vielen Dank im Voraus! Das Programm speichert die Zugangsdaten
eines Veeam-Kontos. Am wichtigsten sind deshalb Probleme mit der Kennwortspeicherung, der Zertifikatsprüfung und der HTML-Ausgabe.

- Bitte **vertraulich** über den Reiter *Security* des Repositorys → **Report a vulnerability** melden, nicht als
  öffentliches Issue, damit das Problem behoben werden kann, bevor es bekannt wird.
- Beschreibe, was betroffen ist, wie es sich ausnutzen lässt und – wenn möglich – wie es sich nachstellen lässt.
- Entferne Kennwörter, Servernamen und andere vertrauliche Daten aus Protokollen und Screenshots.
- Es gibt keine garantierte Reaktionszeit; Korrekturen gibt es nur in der jeweils neuesten Version.

## Checkliste für den sicheren Betrieb

- Verwende ein eigenes Veeam-Konto, das nur die Rolle *Backup Viewer* hat ([Schritt 1](docs/de/1-veeam-einrichten.md)).
- Erlaube den Zugriff auf den Port der REST API nur vom Überwachungsrechner aus.
- Vergleiche bei der Einrichtung den Fingerabdruck des Zertifikats und nutze `--insecure` nicht dauerhaft: Es schaltet die Zertifikatsprüfung ab.
- Nutze ein Profil statt eines Kennworts in der Befehlszeile oder in den PRTG-Parametern. Administratoren des Rechners können
  das im Profil gespeicherte Kennwort entschlüsseln ([Details](docs/de/2-programm-einrichten.md#wo-liegt-mein-kennwort)).
- Behandle das HTML-Dashboard vertraulich: Es enthält Namen von Jobs, Servern und Repositories. Veröffentliche es nur intern,
  möglichst mit Zugriffsschutz.
- Lade das Programm nur aus den [Releases](https://github.com/joerg-hermanns/Veeam-REST-Monitoring/releases) dieses
  Repositorys und vergleiche den SHA-256-Wert. Die veröffentlichte EXE ist nicht signiert; du kannst sie
  [selbst signieren](docs/de/2-programm-einrichten.md#falls-der-virenscanner-das-programm-blockiert).
