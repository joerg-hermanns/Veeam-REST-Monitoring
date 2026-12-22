# Step 1: Set up access in Veeam

**English** · [Deutsch](de/1-veeam-einrichten.md)

Goal: a dedicated account that may **only read** in Veeam. Time needed: about 10 minutes.
Once, you need an account with the *Backup Administrator* role in the Veeam console.

> **Why a dedicated account?** Do not use your administrator account. With the read-only account, even someone who steals the
> password cannot delete backups or change jobs.

## 1.1 Check the requirements

| What | Requirement |
|---|---|
| Veeam Backup & Replication | 12.0 or newer. Transferred data is available from 12.3, proxy status from 13.0 |
| Network | The machine running the monitor (with PRTG: the **probe machine**) can reach the backup server on **TCP 9419** |
| License | Depending on edition and license model, the REST API may be restricted. The test in 1.2 shows whether it is reachable |

According to Veeam, version 13 also offers the REST API on **port 443**; 9419 remains available for compatibility.
If 9419 is closed in your environment, enter the server as `servername:443` later on.

## 1.2 Check that the REST API is reachable

On the machine that will run the monitor, open **PowerShell** (Start menu → type "PowerShell") and replace `veeam01` with your server:

```powershell
Test-NetConnection veeam01 -Port 9419
```

- `TcpTestSucceeded : True` → all good, continue with 1.3.
- `TcpTestSucceeded : False` → check in this order:
  1. Is the server name correct? If it works with the IP address, the problem is DNS.
  2. Is the REST API service running on the backup server? (Open `services.msc` and look for a Veeam service with "REST" in its name; its status must be "Running")
  3. Is a firewall blocking it? On a Windows backup server you can add a rule in PowerShell **as administrator**. Enter the address of the monitoring machine so that the port is not open to everyone:

     ```powershell
     New-NetFirewallRule -DisplayName "Veeam REST API (Monitoring)" -Direction Inbound -Protocol TCP -LocalPort 9419 -RemoteAddress 192.168.1.50 -Action Allow
     ```

## 1.3 Create the user account

**With Active Directory:** create a normal user in *Active Directory Users and Computers*, e.g. `svc-veeam-monitor`.
It needs no special groups; "Domain Users" is enough.

**Without Active Directory (Windows backup server):** open PowerShell as administrator on the backup server. The command asks for the password:

```powershell
New-LocalUser -Name "svc-veeam-monitor" -Description "Read-only monitoring access" -PasswordNeverExpires -Password (Read-Host "Password" -AsSecureString)
```

**Veeam Software Appliance (Linux, version 13 and newer):** users are managed in the *Veeam Host Management* console there; alternatively you can use an AD account.

> ⚠️ The account must **not** be a member of the backup server's local administrators. Such accounts may always have full access
> in Veeam, no matter which role you assign.

## 1.4 Assign the read-only role in Veeam

**In the Veeam console (versions 12 and 13):**

1. Open the Veeam console and log in as administrator.
2. Click the **main menu** (≡) at the top left → **Users and Roles** (version 13: *Users & Roles*) → **Security** tab.
3. Click **Add…**.
4. Enter the user:
   - Version 12: `DOMAIN\svc-veeam-monitor`, for a local account `BACKUPSERVER\svc-veeam-monitor`
   - Version 13: for AD accounts `svc-veeam-monitor@domain.local`
5. For **Role**, select **Veeam Backup Viewer** (version 13: *Backup Viewer*).
6. Confirm with **OK**, then **OK** again.

**In the version 13 web UI:** **Configuration** → **Users & Roles** → **Add** → type *User* → name and role *Backup Viewer* → **OK**.

## 1.5 If multi-factor authentication (MFA) is enabled

The REST API does not support MFA. If it is switched on in Veeam, the account must be marked as a service account:

1. Open **Users and Roles** → **Security** again.
2. Select the account → **Edit…**
3. Tick **This is a service account (disables multi-factor authentication)** → **OK**.

Keep MFA enabled for all other accounts.

## 1.6 What the read-only account can see – and what it cannot

| Information | Backup Viewer | Backup Administrator |
|---|:---:|:---:|
| Jobs, runs, transferred data | ✅ | ✅ |
| Repositories and free space | ✅ | ✅ |
| Proxies (13.0 and newer) | ✅ | ✅ |
| Last configuration backup | ✅ | ✅ |
| Malware events | only in newer 13.x versions, according to Veeam | ✅ |
| License term, build number | ❌ | ✅ |

Missing permissions are not a problem: the values in question are simply left out. We recommend the read-only account; license
monitoring alone does not justify having an administrator account on the monitoring server.

## Alternative from Veeam 13.2: application instead of user

Veeam 13.2 can register "applications" with a client ID and client secret and assign them the *Backup Viewer* role.
The program supports this during setup:

```powershell
.\VeeamRestMonitor.exe setup --client-id "urn:veeam:oauth:client:app-…"
```

Note that the secret has an expiry date and must be renewed afterwards.

➡️ Continue with [step 2: set up the program](2-set-up-program.md)
