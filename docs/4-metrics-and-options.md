# Metrics and options

**English** · [Deutsch](de/4-metriken-und-optionen.md)

## How things are counted

- **Interval:** runs that **ended** within the period are counted. A run that started 30 hours ago and failed an hour ago therefore counts towards the last 24 hours. The backup server's clock is decisive.
- **Job runs:** backup, backup copy, replication, agent, file backup, SureBackup and database log backup, plus everything that belongs to a listed job. Restores do not count.
- **Repository "in use":** contains backups or is the target of a job. Unused repositories appear in the dashboard but do not trigger an alarm.
- **Scale-out repositories** are evaluated through their extents, so nothing is counted twice.
- **Several repositories on the same volume** count only once in *Total free space* and *Total capacity*. The channels per repository keep showing the full values of the volume, and the dashboard notes "Same volume as: …".
  The REST API provides no volume ID, so the program derives it. Two repositories are treated as one volume if one of these applies:
  - **Identical free space:** the free space reported by Veeam is exactly the same, regardless of server and path (e.g. several NFS exports of one volume). Full volumes with 0 bytes free are excluded.
  - **Same location:** same server and drive letter (Windows), same server and first two folders such as `/mnt/backup` (Linux), or same file server and share – plus the same capacity and similar free space (at most 10 % of the capacity apart).

  If the values within a volume differ, the lowest free space and the largest capacity count.
  Different paths, e.g. two NFS exports, are only recognized while Veeam reports identical values. If Veeam refreshes the repositories at different times during a backup, the totals may briefly count the volume twice. Conversely, separate disks of the same size mounted as folders below one drive letter can be mistaken for one volume if they are filled similarly.
- **Object storage** often reports no capacity; there is no percentage in that case.

## Channels and their source

| Channel (default: English) | German (`--lang de`) | REST endpoint | Since version |
|---|---|---|---|
| Status | Status | summary of all checks | 12.0 |
| Jobs running / enabled / disabled | Jobs laufend / aktiviert / deaktiviert | `/jobs/states` | 12.0 |
| Jobs failed (interval): at least one failed run | Jobs fehlerhaft (Intervall) | `/sessions` | 12.0 |
| Jobs failed (current): last result is "Failed" | Jobs fehlerhaft (aktuell) | `/jobs/states`, `/sessions` | 12.0 |
| Jobs with warnings (interval), Runs successful (interval) | Jobs mit Warnung (Intervall), Läufe erfolgreich (Intervall) | `/sessions` | 12.0 |
| Data transferred / read (interval) | Daten übertragen / gelesen (Intervall) | `/taskSessions` | 12.3 |
| Time since last success | Zeit seit letztem Erfolg | `/jobs/states`, `/sessions` | 12.0 |
| Repositories in use | Repositories in Verwendung | `/backupInfrastructure/repositories/states` | 12.0 |
| Repositories offline | Repositories offline | same; Veeam provides no online status before 12.3 | 12.3 |
| Lowest free space, Total free space, Total capacity | Niedrigster freier Speicher, Freier Speicher gesamt, Gesamtkapazität | same | 12.0 |
| Per repository: Free % …, Free …, Capacity … | Je Repository: Frei % …, Frei …, Kapazität … | same | 12.0 |
| Proxies offline | Proxys offline | `/backupInfrastructure/proxies/states` | 13.0 |
| Malware events (interval) | Malware-Ereignisse (Intervall) | `/malwareDetection/events` | 12.1, for the role see step 1.6 |
| Configuration backup age | Alter Konfigurationssicherung | `/sessions` | 12.0 |
| License days left | Lizenz Resttage | `/license` | 12.3, administrator only |

"Transferred" is the amount Veeam sends from the source to the target data mover after compression and deduplication. For backup copies the same payload counts again, because it is transferred again.

## When the status changes

| Event | Status | Option |
|---|---|---|
| Last result of an enabled job is "Failed" | Error | `--exclude-jobs "A*,B*"` |
| Job failed in the interval but succeeded afterwards | Warning | |
| Job ended with a warning | Warning | `--ignore-job-warnings` |
| Last successful job run too long ago | warning from 30 h, error from 78 h | `--age-warn`, `--age-crit` (0 = off) |
| Free space in a repository in use | warning below 15 %, error below 5 % | `--free-warn`, `--free-crit`, `--exclude-repos` |
| Repository in use is offline | Error | |
| Enabled proxy is offline | Warning | |
| Malware: infected / suspicious | Error / warning | |
| Configuration backup missing or older than 72 h | Warning | `--config-warn` (0 = off) |
| License expires | warning below 30 days, error below 7 | `--license-warn`, `--license-crit` |
| An additional query fails unexpectedly | Warning | |

**No backups at the weekend?** Then the 30-hour threshold causes a warning on Sundays. Set `--age-warn 76`.

**Language:** `--lang en` (default) or `--lang de`; with `setup` the choice is stored in the profile.

`VeeamRestMonitor.exe help` shows all options (in German: `help --lang de`). Order of evaluation: defaults → profile → PRTG environment → command line.

## API versions

During setup the program determines the highest common API revision (`1.3-rev1` to `1.1-rev0`) and remembers it. Newer Veeam versions
continue to accept older revisions. Only read requests are sent; the only POST calls are login and logout.
