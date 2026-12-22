# Schritt 1: Zugang in Veeam einrichten

[English](../1-set-up-veeam.md) · **Deutsch**

Ziel: ein eigenes Konto, das in Veeam **nur lesen** darf. Dauer: etwa 10 Minuten.
Du brauchst einmalig ein Konto mit der Rolle *Backup Administrator* in der Veeam-Konsole.

> **Warum ein eigenes Konto?** Verwende nicht dein Administratorkonto. Mit dem Lesekonto kann selbst jemand, der das
> Kennwort erbeutet, keine Backups löschen oder Jobs ändern.

## 1.1 Voraussetzungen prüfen

| Was | Anforderung |
|---|---|
| Veeam Backup & Replication | 12.0 oder neuer. Die übertragene Datenmenge gibt es ab 12.3, der Proxy-Status ab 13.0 |
| Netzwerk | Der Rechner mit dem Monitor (bei PRTG: der **Probe-Rechner**) erreicht den Backup-Server über **TCP 9419** |
| Lizenz | Je nach Edition und Lizenzmodell kann die REST API eingeschränkt sein. Ob sie bei dir läuft, zeigt der Test in 1.2 |

Veeam 13 bietet die REST API laut Hersteller zusätzlich auf **Port 443** an; 9419 bleibt aus Kompatibilitätsgründen möglich.
Ist 9419 bei dir geschlossen, gib den Server später als `servername:443` an.

## 1.2 Prüfen, ob die REST API erreichbar ist

Öffne auf dem Rechner, auf dem der Monitor laufen soll, die **PowerShell** (Startmenü → „PowerShell“ eintippen) und ersetze `veeam01` durch deinen Server:

```powershell
Test-NetConnection veeam01 -Port 9419
```

- `TcpTestSucceeded : True` → alles gut, weiter mit 1.3.
- `TcpTestSucceeded : False` → prüfe der Reihe nach:
  1. Stimmt der Servername? Klappt es mit der IP-Adresse, liegt es am DNS.
  2. Läuft auf dem Backup-Server der REST-API-Dienst? (`services.msc` öffnen und nach einem Veeam-Dienst mit „REST“ im Namen suchen; Status muss „Wird ausgeführt“ sein)
  3. Blockiert eine Firewall? Auf einem Windows-Backup-Server legst du bei Bedarf in einer PowerShell **als Administrator** eine Regel an. Trage die Adresse des Monitor-Rechners ein, damit der Port nicht für alle offen ist:

     ```powershell
     New-NetFirewallRule -DisplayName "Veeam REST API (Monitoring)" -Direction Inbound -Protocol TCP -LocalPort 9419 -RemoteAddress 192.168.1.50 -Action Allow
     ```

## 1.3 Benutzerkonto anlegen

**Mit Active Directory:** Lege in *Active Directory-Benutzer und -Computer* einen normalen Benutzer an, z. B. `svc-veeam-monitor`.
Er braucht keine besonderen Gruppen; „Domänen-Benutzer“ genügt.

**Ohne Active Directory (Windows-Backup-Server):** Öffne auf dem Backup-Server die PowerShell als Administrator. Der Befehl fragt das Kennwort ab:

```powershell
New-LocalUser -Name "svc-veeam-monitor" -Description "Nur-Lese-Zugriff Monitoring" -PasswordNeverExpires -Password (Read-Host "Kennwort" -AsSecureString)
```

**Veeam Software Appliance (Linux, ab Version 13):** Benutzer werden dort in der *Veeam Host Management*-Konsole verwaltet, alternativ kannst du ein AD-Konto verwenden.

> ⚠️ Das Konto darf **nicht** Mitglied der lokalen Administratoren des Backup-Servers sein. Solche Konten haben in Veeam
> unter Umständen immer Vollzugriff, egal welche Rolle du zuweist.

## 1.4 Leserolle in Veeam zuweisen

**In der Veeam-Konsole (Version 12 und 13):**

1. Veeam-Konsole öffnen und als Administrator anmelden.
2. Oben links auf das **Hauptmenü** (≡) klicken → **Users and Roles** (Version 13: *Users & Roles*) → Reiter **Security**.
3. Auf **Add…** klicken.
4. Den Benutzer eintragen:
   - Version 12: `DOMAIN\svc-veeam-monitor`, bei lokalem Konto `BACKUPSERVER\svc-veeam-monitor`
   - Version 13: für AD-Konten `svc-veeam-monitor@domain.local`
5. Bei **Role** den Eintrag **Veeam Backup Viewer** (Version 13: *Backup Viewer*) wählen.
6. Mit **OK** bestätigen, noch einmal **OK**.

**In der Web-Oberfläche von Version 13:** **Configuration** → **Users & Roles** → **Add** → Type *User* → Name und Rolle *Backup Viewer* → **OK**.

## 1.5 Wenn Mehr-Faktor-Anmeldung (MFA) aktiv ist

Die REST API unterstützt keine MFA. Ist sie in Veeam eingeschaltet, muss das Konto als Dienstkonto markiert werden:

1. Wieder **Users and Roles** → **Security** öffnen.
2. Das Konto auswählen → **Edit…**
3. Haken bei **This is a service account (disables multi-factor authentication)** setzen → **OK**.

Lass MFA für alle anderen Konten eingeschaltet.

## 1.6 Was das Lesekonto sieht – und was nicht

| Information | Backup Viewer | Backup Administrator |
|---|:---:|:---:|
| Jobs, Läufe, übertragene Daten | ✅ | ✅ |
| Repositories und freier Speicher | ✅ | ✅ |
| Proxys (ab 13.0) | ✅ | ✅ |
| Letzte Konfigurationssicherung | ✅ | ✅ |
| Malware-Ereignisse | laut Veeam erst in neueren 13er-Versionen | ✅ |
| Lizenz-Restlaufzeit, Build-Nummer | ❌ | ✅ |

Fehlende Rechte sind kein Problem: Die betreffenden Werte werden weggelassen. Wir empfehlen das Lesekonto; die Lizenzüberwachung
allein rechtfertigt kein Administratorkonto auf dem Monitoring-Server.

## Alternative ab Veeam 13.2: Anwendung statt Benutzer

Veeam 13.2 kann „Applications“ mit Client-ID und Client-Secret registrieren, denen die Rolle *Backup Viewer* zugewiesen wird.
Das Programm unterstützt das beim Einrichten:

```powershell
.\VeeamRestMonitor.exe setup --client-id "urn:veeam:oauth:client:app-…"
```

Beachte, dass das Secret ein Ablaufdatum hat und danach erneuert werden muss.

➡️ Weiter mit [Schritt 2: Programm einrichten](2-programm-einrichten.md)
