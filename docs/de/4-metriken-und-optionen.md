# Metriken und Optionen

[English](../4-metrics-and-options.md) · **Deutsch**

## Wie gezählt wird

- **Intervall:** Gezählt werden Läufe, die im Zeitraum **beendet** wurden. Ein Lauf, der vor 30 Stunden begann und vor einer Stunde scheiterte, zählt also in den letzten 24 Stunden. Maßgeblich ist die Uhr des Backup-Servers.
- **Jobläufe:** Backup, Backup-Kopie, Replikation, Agent, Dateisicherung, SureBackup und Datenbank-Protokollsicherung sowie alles, was zu einem gelisteten Job gehört. Wiederherstellungen zählen nicht.
- **Repository „in Verwendung“:** enthält Backups oder ist Ziel eines Jobs. Ungenutzte Repositories erscheinen im Dashboard, lösen aber keinen Alarm aus.
- **Scale-out-Repositories** werden über ihre Extents ausgewertet, damit nichts doppelt zählt.
- **Mehrere Repositories auf demselben Laufwerk** zählen bei *Freier Speicher gesamt* und *Gesamtkapazität* nur einmal. Die Kanäle je Repository zeigen weiterhin die vollen Werte des Laufwerks, und im Dashboard steht „Gleiches Laufwerk wie: …“.
  Die REST API liefert keine Laufwerks-ID, deshalb leitet das Programm sie ab. Zwei Repositories gelten als ein Laufwerk, wenn eine dieser Bedingungen zutrifft:
  - **Identischer freier Speicher:** Der von Veeam gemeldete freie Speicher ist exakt gleich, unabhängig von Server und Pfad (z. B. mehrere NFS-Freigaben eines Laufwerks). Volle Laufwerke mit 0 Byte frei sind ausgenommen.
  - **Gleicher Ort:** gleicher Server und Laufwerksbuchstabe (Windows), gleicher Server und gleiche erste zwei Ordner wie `/mnt/backup` (Linux) oder gleicher Dateiserver und Freigabe – dazu gleiche Kapazität und ähnlicher freier Speicher (höchstens 10 % der Kapazität Unterschied).

  Weichen die Werte innerhalb eines Laufwerks voneinander ab, zählen der niedrigste freie Speicher und die größte Kapazität.
  Unterschiedliche Pfade, z. B. zwei NFS-Freigaben, werden nur erkannt, solange Veeam identische Werte meldet. Aktualisiert Veeam die Repositories während einer Sicherung zu verschiedenen Zeiten, kann das Laufwerk in den Summen kurzzeitig doppelt zählen. Umgekehrt können getrennte, gleich große Platten, die als Ordner unter einem Laufwerksbuchstaben eingebunden sind, bei ähnlicher Belegung als ein Laufwerk gelten.
- **Objektspeicher** meldet oft keine Kapazität; dann gibt es keinen Prozentwert.

## Kanäle und Herkunft

| Kanal (Standard: Englisch) | Deutsch (`--lang de`) | REST-Endpunkt | Ab Version |
|---|---|---|---|
| Status | Status | Zusammenfassung aller Prüfungen | 12.0 |
| Jobs running / enabled / disabled | Jobs laufend / aktiviert / deaktiviert | `/jobs/states` | 12.0 |
| Jobs failed (interval) | Jobs fehlerhaft (Intervall): mind. ein Lauf gescheitert | `/sessions` | 12.0 |
| Jobs failed (current) | Jobs fehlerhaft (aktuell): letztes Ergebnis ist „Failed“ | `/jobs/states`, `/sessions` | 12.0 |
| Jobs with warnings (interval), Runs successful (interval) | Jobs mit Warnung, Läufe erfolgreich | `/sessions` | 12.0 |
| Data transferred / read (interval) | Daten übertragen / gelesen | `/taskSessions` | 12.3 |
| Time since last success | Zeit seit letztem Erfolg | `/jobs/states`, `/sessions` | 12.0 |
| Repositories in use | Repositories in Verwendung | `/backupInfrastructure/repositories/states` | 12.0 |
| Repositories offline | Repositories offline | ebenso; vor 12.3 liefert Veeam keinen Online-Status | 12.3 |
| Lowest free space, Total free space, Total capacity | Niedrigster freier Speicher, Freier Speicher gesamt, Gesamtkapazität | ebenso | 12.0 |
| Je Repository: Free % …, Free …, Capacity … | Frei % …, Frei …, Kapazität … | ebenso | 12.0 |
| Proxies offline | Proxys offline | `/backupInfrastructure/proxies/states` | 13.0 |
| Malware events (interval) | Malware-Ereignisse | `/malwareDetection/events` | 12.1, Rolle siehe Schritt 1.6 |
| Configuration backup age | Alter Konfigurationssicherung | `/sessions` | 12.0 |
| License days left | Lizenz Resttage | `/license` | 12.3, nur Administrator |

„Übertragen“ ist die Menge, die Veeam nach Komprimierung und Deduplizierung vom Quell- zum Ziel-Data-Mover sendet. Bei Backup-Kopien zählt dieselbe Nutzlast erneut, weil sie erneut übertragen wird.

## Wann der Status wechselt

| Ereignis | Status | Option |
|---|---|---|
| Letztes Ergebnis eines aktivierten Jobs ist „Failed“ | Fehler | `--exclude-jobs "A*,B*"` |
| Job war im Intervall fehlerhaft, danach erfolgreich | Warnung | |
| Job endete mit Warnung | Warnung | `--ignore-job-warnings` |
| Letzter erfolgreicher Joblauf zu lange her | ab 30 h Warnung, ab 78 h Fehler | `--age-warn`, `--age-crit` (0 = aus) |
| Freier Speicher im genutzten Repository | unter 15 % Warnung, unter 5 % Fehler | `--free-warn`, `--free-crit`, `--exclude-repos` |
| Genutztes Repository offline | Fehler | |
| Aktivierter Proxy offline | Warnung | |
| Malware: infiziert / verdächtig | Fehler / Warnung | |
| Konfigurationssicherung fehlt oder älter als 72 h | Warnung | `--config-warn` (0 = aus) |
| Lizenz läuft ab | unter 30 Tagen Warnung, unter 7 Fehler | `--license-warn`, `--license-crit` |
| Zusatzabfrage schlägt unerwartet fehl | Warnung | |

**Keine Sicherung am Wochenende?** Dann erzeugt die 30-Stunden-Schwelle sonntags eine Warnung. Setze `--age-warn 76`.

**Sprache:** `--lang en` (Standard) oder `--lang de`; bei `setup` wird die Wahl im Profil gespeichert.

Alle Optionen zeigt `VeeamRestMonitor.exe help` (auf Deutsch: `help --lang de`). Reihenfolge der Auswertung: Standardwerte → Profil → PRTG-Umgebung → Kommandozeile.

## API-Versionen

Das Programm ermittelt bei der Einrichtung die höchste gemeinsame API-Revision (`1.3-rev1` bis `1.1-rev0`) und merkt sie sich. Neuere Veeam-Versionen
akzeptieren ältere Revisionen weiterhin. Es werden ausschließlich lesende Anfragen gestellt; die einzigen POST-Aufrufe sind An- und Abmeldung.
