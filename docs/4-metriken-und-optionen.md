# Metriken und Optionen

## Wie gezählt wird

- **Intervall:** Gezählt werden Läufe, die im Zeitraum **beendet** wurden. Ein Lauf, der vor 30 Stunden begann und vor einer Stunde scheiterte, zählt also in den letzten 24 Stunden. Maßgeblich ist die Uhr des Backup-Servers.
- **Jobläufe:** Backup, Backup-Kopie, Replikation, Agent, Dateisicherung, SureBackup und Datenbank-Protokollsicherung sowie alles, was zu einem gelisteten Job gehört. Wiederherstellungen zählen nicht.
- **Repository „in Verwendung“:** enthält Backups oder ist Ziel eines Jobs. Ungenutzte Repositories erscheinen im Dashboard, lösen aber keinen Alarm aus.
- **Scale-out-Repositories** werden über ihre Extents ausgewertet, damit nichts doppelt zählt.
- **Objektspeicher** meldet oft keine Kapazität; dann gibt es keinen Prozentwert.

## Kanäle und Herkunft

| Kanal | REST-Endpunkt | Ab Version |
|---|---|---|
| Status | Zusammenfassung aller Prüfungen | 12.0 |
| Jobs laufend / aktiviert / deaktiviert | `/jobs/states` | 12.0 |
| Jobs fehlerhaft (Intervall): mind. ein Lauf gescheitert | `/sessions` | 12.0 |
| Jobs fehlerhaft (aktuell): letztes Ergebnis ist „Failed“ | `/jobs/states`, `/sessions` | 12.0 |
| Jobs mit Warnung, Läufe erfolgreich | `/sessions` | 12.0 |
| Daten übertragen / gelesen | `/taskSessions` | 12.3 |
| Zeit seit letztem Erfolg | `/jobs/states`, `/sessions` | 12.0 |
| Repositories in Verwendung | `/backupInfrastructure/repositories/states` | 12.0 |
| Repositories offline | ebenso; vor 12.3 liefert Veeam keinen Online-Status | 12.3 |
| Niedrigster / gesamter freier Speicher, frei je Repository | ebenso | 12.0 |
| Proxys offline | `/backupInfrastructure/proxies/states` | 13.0 |
| Malware-Ereignisse | `/malwareDetection/events` | 12.1, Rolle siehe Schritt 1.6 |
| Alter Konfigurationssicherung | `/sessions` | 12.0 |
| Lizenz Resttage | `/license` | 12.3, nur Administrator |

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

Alle Optionen zeigt `VeeamRestMonitor.exe help`. Reihenfolge der Auswertung: Standardwerte → Profil → PRTG-Umgebung → Kommandozeile.

## API-Versionen

Das Programm ermittelt bei der Einrichtung die höchste gemeinsame API-Revision (`1.3-rev1` bis `1.1-rev0`) und merkt sie sich. Neuere Veeam-Versionen
akzeptieren ältere Revisionen weiterhin. Es werden ausschließlich lesende Anfragen gestellt; die einzigen POST-Aufrufe sind An- und Abmeldung.
