# Step 3b: HTML dashboard

**English** · [Deutsch](de/3b-dashboard.md)

**The easiest way:** double-click `VeeamRestMonitor.exe`. The first time it starts the setup, afterwards the dashboard opens in the browser.

On the command line:

```powershell
.\VeeamRestMonitor.exe html --out "C:\Reports\veeam.html" --open
```

The result is a single file without external dependencies. You can send it, archive it or publish it through a web server,
and it adapts to light and dark mode.

> The page contains job, server and repository names. Publish it internally only, preferably with access protection.

## Keep it up to date

**Option A – keep a window open** (e.g. for a wall display). The page reloads itself:

```powershell
.\VeeamRestMonitor.exe html --out "C:\Reports\veeam.html" --open --watch 5
```

**Option B – Task Scheduler**, also runs when nobody is logged in. In PowerShell as administrator, adjust the paths:

```powershell
$action  = New-ScheduledTaskAction -Execute "C:\Tools\VeeamRestMonitor\VeeamRestMonitor.exe" -Argument 'html --out "C:\Reports\veeam.html"'
$trigger = New-ScheduledTaskTrigger -Once -At (Get-Date) -RepetitionInterval (New-TimeSpan -Minutes 15)
Register-ScheduledTask -TaskName "Veeam Dashboard" -Action $action -Trigger $trigger -User "SYSTEM"
```

**Option C – PRTG writes it too:** the `--html` option on the sensor, see [PRTG sensor](3a-prtg-sensor.md#34-variants).

If a query fails, the page clearly shows "No data from the Veeam server" instead of an outdated green state. With option C the last page
remains as it was and PRTG reports the error; check the "As of" field.
