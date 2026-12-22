# Veeam-REST-Monitoring

**English** · [Deutsch](README.de.md)

> [!WARNING]
> **Hobby project – use at your own risk, no support.**
> This is a private hobby project. Anyone who installs, runs or forks it does so **entirely at their own risk**.
> There is **no warranty and no support**: I cannot and will not answer questions, help with installations or fix problems on request.
> The program only reads from Veeam, but it can contain errors and miss a problem. Do not rely on it as your only check:
> keep an eye on Veeam itself and test regularly that your backups can be restored.
>
> **Found a real security vulnerability?** I would be very grateful for a hint – please report it privately via
> *Security → Report a vulnerability* on GitHub (see [SECURITY.md](SECURITY.md)), not as a public issue.

Monitors **Veeam Backup & Replication 12 and 13** through the REST API – as a standalone **HTML dashboard** and as a **PRTG sensor**. One small EXE, no installation, read-only access.

![Dashboard with demo data](docs/dashboard.png)

## What does it monitor?

- **Jobs:** enabled, running, disabled, failed in the interval, still failing, with warnings
- **Data volume:** transferred and read in the interval
- **Repositories:** in use, offline, free space and capacity in total and per repository
- **Also:** time since the last successful backup (notices when *nothing* runs any more), proxies, configuration backup age, malware events, license term

The evaluation interval is freely selectable (`90m`, `24h`, `7d` …), and so are all thresholds.

**[Download the latest version](https://github.com/joerg-hermanns/Veeam-REST-Monitoring/releases/latest)**

## Three steps

1. [Set up a read-only account in Veeam](docs/1-set-up-veeam.md)
2. [Set up the program](docs/2-set-up-program.md) – a wizard guides you through it
3. [Create the PRTG sensor](docs/3a-prtg-sensor.md) and/or [use the HTML dashboard](docs/3b-dashboard.md)

Reference: [metrics, thresholds and options](docs/4-metrics-and-options.md)

```powershell
.\VeeamRestMonitor.exe setup
```

## Language

The program uses **English** by default. Choose German in the setup wizard (first question) or with `--lang de`:

```powershell
.\VeeamRestMonitor.exe setup --lang de
```

The choice is stored in the profile and applies to the dashboard, the PRTG sensor and all messages. `--lang` on a single call takes precedence.

## Features

- **Lightweight:** compiled program, about 9 requests per scan, exits immediately
- **Secure:** the *Backup Viewer* role is sufficient, the password is encrypted with DPAPI, and the certificate is pinned instead of switching validation off
- **Honest:** missing or incomplete data is reported and never shown as "OK"

## Build it yourself

All you need is Windows; the build uses the C# compiler included in the .NET Framework.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The tests run against a simulated Veeam server (requires Python 3.11+ and `openssl` in the path):

```powershell
python tests/run_tests.py
```

## Background

Developed from the official [OpenAPI specifications](https://helpcenter.veeam.com/references/vbr/13/rest/) (1.1-rev0 to 1.3-rev3), in use with a real Veeam server and covered by automated tests.

Not an official product of Veeam or Paessler. Product names are trademarks of their respective owners.
