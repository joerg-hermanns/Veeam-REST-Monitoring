# Step 3a: Create the sensor in PRTG

**English** · [Deutsch](de/3a-prtg-sensor.md)

Prerequisite: [step 1](1-set-up-veeam.md) and [step 2](2-set-up-program.md) are done, and the EXE is on the probe machine in
`…\PRTG Network Monitor\Custom Sensors\EXEXML`. In a PRTG cluster it must be present and set up on every node.
PRTG Hosted Monitor can only run the sensor through your own remote probe.

## 3.1 Add the sensor

1. In PRTG, open the device of your Veeam server (or create it with **Add Device**).
2. **Add Sensor** → search for **EXE/Script Advanced** and select it.
   Do not use the simple "EXE/Script" type, which only understands a single value.
3. Settings:

| Field | Value |
|---|---|
| Sensor Name | `Veeam Backup` |
| EXE/Script | `VeeamRestMonitor.exe` |
| Parameters | `prtg --profile "default"` |
| Environment | keep the default |
| Security Context | keep the default (account of the probe service) |
| Mutex Name | empty; with several Veeam sensors use `veeam` for all of them, so they run one after another |
| Timeout (Sec.) | `60` |
| Scanning Interval | **15 minutes** (switch off inheritance) |

4. Confirm with **Create**. The channels appear after the first scan.

## 3.2 At a glance

The **Status** channel summarizes everything:

| Value | Sensor | Meaning |
|:---:|---|---|
| 0 | 🟢 Up | Everything is fine |
| 1 | 🟡 Warning | Worth a look, e.g. space is getting low |
| 2 | 🔴 Down | Action required, e.g. a job failed |

The sensor message names the causes, for example: *"1 job(s) failed: SQL-Server; Repository Extent A has only 2.9 % free (1.17 TB of 40 TB)"*.
If the Veeam server cannot be reached, the sensor goes Down and shows the reason.

**Tip:** click the pin symbol of the *Status* channel (or *Lowest free space*) to make it the primary channel.

**Your own limits:** the program evaluates all thresholds itself, and you set them through options. The reason: PRTG accepts limits
from a script only during the very first scan. You can add further limits per channel in PRTG at any time.

## 3.3 Optional: "OK / Warning / Error" instead of 0 / 1 / 2

1. Copy the file from `prtg\lookups` – `veeamrestmonitor.status.ovl` (English) or `veeamrestmonitor.status.de.ovl` (German), matching the profile's language – to `…\PRTG Network Monitor\lookups\custom` on the **PRTG core server**.
2. In PRTG: **Setup → System Administration → Administrative Tools → Load Lookups and File Lists**.
3. **Recreate** the sensor, this time with the parameters `prtg --profile "default" --lookups`.

## 3.4 Variants

| Goal | Parameters |
|---|---|
| Weekly view | `prtg --profile "default" --interval 7d` |
| Also write the HTML dashboard (one query for both) | `prtg --profile "default" --html "C:\inetpub\wwwroot\veeam.html"` |
| Separate sensors for jobs and storage | `prtg --profile "default" --view jobs` and `… --view repos` |
| Many repositories (3 channels each; PRTG officially supports 50 channels, i.e. up to 10 repositories in the full sensor and 14 here) | `prtg --profile "default" --view repos --max-repos 14` |
| German channel names and messages, regardless of the profile | `prtg --profile "default" --lang de` |
| Exclude test jobs | `prtg --profile "default" --exclude-jobs "Test*,Lab*"` |

**Without a profile, using credentials from PRTG:** store Windows credentials on the device, set *Environment* to **Set placeholders as
environment values** and enter `prtg --prtg-env --thumbprint <SHA-256>` as parameters. The profile is the safer choice: PRTG itself points
out that passwords then end up in environment variables, and that parameters appear in the sensor log. So never write a password directly into the parameters.

## 3.5 Load on the monitoring server

- Compiled program instead of a PowerShell script: measured on a development machine against a test server, a scan took about 0.16 s and 0.15 s of CPU time, then the program exits.
  In practice the response time of your Veeam server is added; `test` displays it.
- About 9 HTTPS requests per scan over one reused connection; filtering takes place on the Veeam server.
- One scan every 15 minutes is plenty for backups. Long intervals such as `30d` read more data – use a separate, hourly sensor for those.
- Hard time limit (50 s), so processes never hang.

## 3.6 Troubleshooting

| Message | Solution |
|---|---|
| Profile … not found or not readable | Run `setup` on **this probe machine**. If the sensor runs under other Windows credentials, that account needs read access to the profile file |
| Veeam rejected the login | Check password and role; with MFA, mark the account as a service account (step 1.5). **Pause** the sensor until then, so repeated failed attempts do not lock the account |
| The TLS certificate … has changed | Was it renewed on purpose? Then run `setup` again. Otherwise investigate the cause |
| Cannot connect to … | Repeat step 1.2 on the probe machine |
| Timeout | Append `--timeout 110` and set the sensor's timeout to 120 |
| *Data transferred* channel is missing | Requires Veeam 12.3 or newer |
| More detailed diagnosis | Sensor → Settings → set **Result Handling** to store the result; you find it in `C:\ProgramData\Paessler\PRTG Network Monitor\Logs\sensors` |

You can also run the sensor call by hand and look at the XML:

```powershell
.\VeeamRestMonitor.exe prtg --profile "default"
```
