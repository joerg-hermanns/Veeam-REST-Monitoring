# Step 2: Set up the program

**English** · [Deutsch](de/2-programm-einrichten.md)

**Where?** On the machine that will run the queries. For PRTG this is the **probe machine**: usually the PRTG server itself, or the
remote probe's machine if you use one. Profiles cannot be copied to other machines.

You need Windows 10/11 or Windows Server 2016 and newer with .NET Framework 4.7.2 or newer (present on current systems). Nothing else has to be installed.

## 2.1 Provide the files

1. Copy `VeeamRestMonitor.exe` and `VeeamRestMonitor.exe.config` to a folder.
   You find them in `VeeamRestMonitor.zip` of the [latest release](https://github.com/joerg-hermanns/Veeam-REST-Monitoring/releases/latest) (extract it first), or in the `dist` folder after [building it yourself](../README.md#build-it-yourself).
   - For PRTG, directly to: `C:\Program Files (x86)\PRTG Network Monitor\Custom Sensors\EXEXML`
   - For the dashboard only: anywhere, e.g. `C:\Tools\VeeamRestMonitor`
2. Windows may block files downloaded from the internet. Right-click the EXE → **Properties** → tick **Unblock** at the bottom → **OK**.

### If the virus scanner blocks the program

Releases that contain a `certificates` folder are digitally signed, with a certificate from a private CA made only for this program. Windows and virus scanners do not know this CA, so you have to allow it once:

- **Virus scanner:** allow the certificate `VeeamRestMonitor-Signing.cer` (or its thumbprint) as a trusted publisher. This also covers future versions.
- **If the scanner only accepts signatures that Windows considers valid:** distribute `VeeamRestMonitor-CA.cer` by group policy under *Computer Configuration → Policies → Windows Settings → Security Settings → Public Key Policies → Trusted Root Certification Authorities*. On a single machine, in PowerShell as administrator in the program folder:

  ```powershell
  Import-Certificate -FilePath .\certificates\VeeamRestMonitor-CA.cer -CertStoreLocation Cert:\LocalMachine\Root
  ```

Only trust the CA if you obtained the files from this project. It is restricted to code signing, and its private key was discarded after the signing certificate had been issued. To check the signature:

```powershell
Get-AuthenticodeSignature .\VeeamRestMonitor.exe | Format-List Status, SignerCertificate, TimeStamperCertificate
```

`Valid` appears once the CA is trusted; before that, Windows reports an untrusted root certificate. `HashMismatch` means the file was modified: do not run it.

## 2.2 Start the setup

1. Start menu → type "PowerShell" → **Run as administrator**.
2. Change to the folder, for example:

   ```powershell
   cd "C:\Program Files (x86)\PRTG Network Monitor\Custom Sensors\EXEXML"
   ```
3. Start the wizard:

   ```powershell
   .\VeeamRestMonitor.exe setup
   ```

The first question sets the language. English is the default; with `de` everything else is in German, including the dashboard and the PRTG channels. This is what it looks like:

```text
Language / Sprache (en/de) [en]:

=== Veeam REST Monitor - Setup ===
Press Enter to accept values in [brackets].

Veeam server (name or IP, optionally :port): veeam01
User (e.g. DOMAIN\svc-prtg-veeam): COMPANY\svc-veeam-monitor
Password: ************

[1/3] Checking connection and certificate ...
The server uses a certificate Windows does not trust (normal for Veeam: self-signed).
  SHA-256:  5D0A…
Trust this certificate? From now on only this exact one is accepted (y/n) [n]: y
      OK, API 1.3-rev1
[2/3] Logging in and reading data ...
      OK, 24 Jobs, 5 Repositories
Evaluation interval (e.g. 24h, 7d) [24h]:
[3/3] Saving profile ...
```

**About the certificate:** Veeam installs a self-signed certificate, so this question is normal. To verify the fingerprint, open
`https://localhost:9419` in a browser on the backup server itself and look at the certificate there. Your password is only
transmitted **after** you agree. If the certificate is renewed later, the sensor reports it; run `setup` again in that case.

## 2.3 Test

```powershell
.\VeeamRestMonitor.exe test
```

Several Veeam servers? Create one profile per server, e.g. `setup --profile branch`, and specify `--profile branch` everywhere afterwards.

## 2.4 Change thresholds permanently

Options given to `setup` are stored in the profile. Example: warning below 20 %, error below 10 % free space, evaluation over 7 days:

```powershell
.\VeeamRestMonitor.exe setup --free-warn 20 --free-crit 10 --interval 7d
```

This rewrites all values of the profile, so specify all deviations from the defaults together. Alternatively, append the options to
a single call or to the parameters in PRTG. All options: [metrics and options](4-metrics-and-options.md).

## 2.5 Change the language later

Run `setup` again and answer the language question differently. Profiles created with the first, German-only version stay in German.

> **Caution with existing PRTG sensors:** the channel names depend on the language. After a change, PRTG creates new channels and the old
> ones no longer receive values. Decide on the language before creating the sensor, or recreate the sensor afterwards.

## Where is my password?

In `C:\ProgramData\VeeamRestMonitor\profiles\<name>.xml`, encrypted with the Windows data protection API (DPAPI) and bound to this machine.
Only SYSTEM (the account the PRTG probe runs under), administrators and the account that ran the setup may read the file.
Anyone who is an administrator on the machine can in principle decrypt the password – one more reason for the read-only account.

➡️ Continue with [step 3a: PRTG sensor](3a-prtg-sensor.md) or [step 3b: HTML dashboard](3b-dashboard.md)
