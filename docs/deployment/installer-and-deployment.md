# Installer and Deployment Architecture

Status: **Draft, waiting for owner review** · ADR-005, ADR-006, ADR-010

## 1. Goals
- A non-technical owner runs **one `FishRestaurantSetup.exe`** on each PC, picks *Primary* or *Secondary*, and ends with a working system. No Visual Studio, no .NET SDK, no SSMS, and no manual SQL.
- Every step is checked. A failed critical prerequisite **stops** the install with a plain-Arabic explanation and a «إعادة المحاولة» (retry) button. Nothing continues silently.
- Upgrades never destroy data, and uninstall never deletes the database or backups.

## 2. Packaging

| Artifact | Contents |
|----------|----------|
| `FishRestaurantSetup.exe` (Inno Setup 6, signed) | Self-contained .NET 10 win-x64 builds of Desktop, StationAgent and Setup. Fonts, VC++ redistributable (only if SkiaSharp needs it), and scripts. Must run as administrator. |
| `FishRestaurantSetup-Full.exe` (optional) | The above + **SQL Server Express offline installation media**, for PCs with no or slow internet. |
| Online variant | Downloads the SQL Express installer from Microsoft at install time (checksum verified) if it is missing. |

- **Self-contained .NET** means no .NET runtime prerequisite on the target PCs.
- Install paths:
  - binaries in `C:\Program Files\FishRestaurant\`;
  - data, config and logs in `C:\ProgramData\FishRestaurant\` (`station.json`, `logs\`, `drafts\`);
  - backups in `D:\FishRestaurantBackups\` by default, or `C:\FishRestaurantBackups\` when there is no second drive. Never under Program Files.

**Why Inno Setup and not WiX/MSI (ADR-006):**
- Inno produces a single exe with straightforward prerequisite and silent-install handling, plus a Pascal script for custom steps.
- The complex interactive steps (DB connectivity, diagnostics, printers, first manager) are done by our own **WPF Setup wizard** written in C#. It reuses the real EF Core migrations, the diagnostics code and the printer code, and it can be re-run later from *Start → Fish Restaurant → Maintenance*.
- MSI/WiX would add a steep authoring cost without real benefit for 2 PCs, and it cannot easily host this C# logic.

## 3. Installer flow

```mermaid
flowchart TD
  S1[1 · Welcome (Arabic, version, license)] --> S2[2 · Workstation type: Primary/Floor 1 · Secondary/Floor 2]
  S2 --> S3[3 · Prerequisite checks]
  S3 -->|fail| X[Explain + Retry / Cancel — never continue]
  S3 -->|ok| S3b[Copy files · install Station Agent service · shortcuts]
  S3b --> S4{Mode}
  S4 -->|Primary| P[4P · Database: install/configure SQL Express · TCP/IP · port · firewall · create DB · migrate · logins]
  S4 -->|Secondary| Q[4S · Connect: server IP · port · credentials · 7-step diagnostics]
  P --> S5[5 · Printers (local) + test print]
  Q --> S5
  S5 --> S6[6 · Initial setup — Primary only: restaurant profile, logo, currency, paper, first manager, tables count]
  S6 --> S7[7 · Summary: install/db/network/printer status, version · Launch app]
```

Steps 1–3 and the file copy are Inno pages. Steps 4–7 are the **Setup wizard** (`FishRestaurant.Setup.exe --mode=install --role=primary|secondary`), which Inno launches elevated. Inno waits for it and reads its exit code; any failure is reported and the installation is rolled back or left re-runnable.

### Step 3: prerequisite checks

| Check | Primary | Secondary | On failure |
|-------|---------|-----------|------------|
| Windows 10 22H2+ / 11, x64 | ✓ | ✓ | Stop |
| Admin rights | ✓ | ✓ | Stop (elevate) |
| Free disk space (≥ 6 GB primary, 1 GB secondary) | ✓ | ✓ | Stop |
| Network adapter up, IPv4 address present | ✓ | ✓ | Stop |
| Network profile is **Private** (otherwise firewall rules for Private don't apply) | ✓ | — | Offer to switch (`Set-NetConnectionProfile`), or explain |
| IP is stable: show the current IPv4 and whether it comes from DHCP. Recommend a DHCP reservation on the router or a static IP (Q-C2). | ✓ | — | Warn (not stop), print the instructions |
| SQL Server Express present (instance `FISHPOS`)? | ✓ install if missing | — | Stop if the install fails; show the SQL setup log path |
| Existing installation → upgrade path (§6) | ✓ | ✓ | — |
| A thermal printer driver installed (at least one printer) | warn | warn | Can configure later |

## 4. Primary (PC1): database provisioning

Done by the Setup wizard. Every action is idempotent, so a re-run after a failure is safe.

1. **Install SQL Server Express** (if missing), silently, with a configuration file:
   `/Q /ACTION=Install /FEATURES=SQLEngine /INSTANCENAME=FISHPOS /SECURITYMODE=SQL /SAPWD=<random> /SQLSVCSTARTUPTYPE=Automatic /TCPENABLED=1 /NPENABLED=0 /SQLSYSADMINACCOUNTS="BUILTIN\Administrators" /IACCEPTSQLSERVERLICENSETERMS /UPDATEENABLED=0`.
   - The version is pinned in Phase 11 (SQL Server 2022 Express or the newest supported Express release at that time; DB size limit 10 GB or more → years of headroom).
2. **Static TCP port:** set `IPAll\TcpPort=1433` (or 14330 if 1433 is in use by another instance) and clear `TcpDynamicPorts` in the instance's `SuperSocketNetLib\Tcp` registry key, then restart the service. **SQL Browser is not needed**, because clients connect to `IP,port`.
3. **Firewall:** `New-NetFirewallRule -DisplayName "FishRestaurant SQL" -Direction Inbound -Protocol TCP -LocalPort <port> -Profile Private -RemoteAddress LocalSubnet -Action Allow`. Only the LAN, only the Private profile.
4. **Create the database** `FishRestaurant` (collation `Arabic_100_CI_AI`) → `ALTER DATABASE … SET READ_COMMITTED_SNAPSHOT ON` → recovery `SIMPLE`.
5. **Apply EF Core migrations** (`Database.MigrateAsync()` with the admin connection) → write `SchemaInfo`.
6. **Security:**
   1. Create the role `app_rw` with its GRANT/DENY rules (see architecture §8).
   2. Create the login and user `fishpos_app` with a random 32-char password, as a member of `app_rw`.
   3. Disable `sa` (its random password is discarded). Admin work uses Windows authentication by local Administrators.
7. **Station config:** register `Workstation(Floor1, IsPrimary)`. Write `station.json` with the DPAPI-encrypted connection string (`Server=127.0.0.1,<port>;Database=FishRestaurant;User Id=fishpos_app;…;Encrypt=True;TrustServerCertificate=True`).
8. **Backup folder:** create it and grant *Modify* to the SQL service account (`NT SERVICE\MSSQL$FISHPOS`), so `BACKUP DATABASE` can write there. Take a first backup and verify it.
9. **Pairing code for PC2:** show the server IP, port and a **one-time pairing code**, as text and a QR code. The code is a short-lived token (stored hashed in the DB, valid 24 h). The secondary uses it to fetch its own credentials, so the owner never has to type a database password.

> **Pairing detail:**
> - When a pairing code is generated, Setup enables a restricted login `fishpos_pair`. **Its password is derived from the pairing code** (PBKDF2), so the code itself is the only secret and no fixed password ships in the installer.
> - That login can only `EXEC dbo.usp_PairStation @machine`, which has no other rights. The procedure registers the Floor 2 workstation and returns the `fishpos_app` credential encrypted with a second key derived from the code. The secondary DPAPI-protects it locally.
> - `fishpos_pair` is disabled again right after a successful pairing, or when the code expires.
> - Fallback: the owner can type the IP/port and the app credentials manually in "advanced" mode.

## 5. Secondary (PC2): connect and verify

1. The owner enters the **server IP** (pre-filled when found by a UDP broadcast from the PC1 agent, or typed), the **port**, and the **pairing code**.
2. **7-step connection diagnostics.** Each step shows ✓/✗ with a precise reason and fix:

| # | Check | How | Failure message → fix |
|---|-------|-----|-----------------------|
| 1 | IP is valid and reachable | Parse → ICMP ping (informational only, since ping may be blocked) + ARP | «عنوان IP غير صحيح» (incorrect IP) / «الجهاز الرئيسي غير متصل بالشبكة» (main PC not on the network) → check the cable/Wi-Fi and that PC1 is on |
| 2 | TCP port open | `TcpClient.ConnectAsync(ip, port)`, 3 s timeout | Refused → «خدمة SQL متوقفة أو TCP/IP غير مفعّل» (SQL service stopped or TCP/IP disabled) → run Maintenance on PC1. Timeout → «جدار الحماية يمنع الاتصال» (firewall blocking the connection) → re-run the firewall fix on PC1 |
| 3 | SQL Server answers | Open a connection; catch `SqlException` numbers (e.g. 53, -2, 10060, 18456) | → mapped to the reasons below |
| 4 | Authentication | Pairing login, then the app login | 18456 → «بيانات الدخول غير صحيحة / رمز الربط منتهي» (incorrect credentials / pairing code expired) → generate a new code on PC1 |
| 5 | Database exists | `DB_ID('FishRestaurant')` | «قاعدة البيانات غير موجودة» (database not found) → complete the primary setup first |
| 6 | Schema compatible | `SchemaInfo.SchemaVersion` vs. the app's supported range | «إصدار البرنامج على هذا الجهاز لا يطابق الجهاز الرئيسي» (this PC's version does not match the main PC) → install the same version |
| 7 | Test query (read + write) | `SELECT` from settings + insert/delete a row in a `ConnectivityProbe` table (allowed for the app role) | «لا توجد صلاحيات كافية» (insufficient permissions) → re-run pairing |

3. Register `Workstation(Floor2)` and save `station.json`.
4. Configure local printers (Floor 2 receipt + **Kitchen**) and run test prints. The local agent prints them, which proves the full queue path end to end.

The same diagnostics screen is available later in *Maintenance* and from the POS "connection lost" banner («تشخيص الاتصال», connection diagnostics).

## 6. Upgrades

```mermaid
flowchart TD
  U1[Run new setup.exe on PC1 (Primary first)] --> U2[Detect installed version + schema version]
  U2 --> U3[Check: Floor 2 app closed? (active UserSessions / agent heartbeat) — ask to close]
  U3 --> U4[Stop Station Agent service; close Desktop]
  U4 --> U5[BACKUP DATABASE … WITH CHECKSUM → RESTORE VERIFYONLY → copy to secondary location]
  U5 -->|verify fails| UX[Stop: no migration without verified backup]
  U5 --> U6[Replace binaries]
  U6 --> U7[Apply pending migrations (each in a transaction where possible)]
  U7 -->|fails| UR[Offer one-click restore of the pre-upgrade backup; keep logs]
  U7 --> U8[Update SchemaInfo; start agent]
  U8 --> U9[Run same setup on PC2 → binaries + agent restart; schema check passes]
```

- Migrations are reviewed for destructive operations (drop or alter column) in code review. Destructive changes use **expand → migrate data → contract** across two releases.
- Until PC2 is upgraded, it refuses to start, with a clear message (EC-12). That is safer than running old code against a new schema.
- The previous binaries are kept in `C:\Program Files\FishRestaurant\_previous\` for a manual rollback.

## 7. Uninstall
- Removes binaries, shortcuts and the Station Agent service.
- **Keeps:** the SQL Server instance, the `FishRestaurant` database, `%ProgramData%\FishRestaurant\` and the backups. The uninstaller says this explicitly and points to the Maintenance tool documentation for deleting data intentionally.

## 8. Backup and restore (operational)

| Item | Design |
|------|--------|
| Scheduler | The PC1 Station Agent, because SQL Server Express has no SQL Agent. |
| Default schedule | Every 4 h between 12:00 and 04:00, plus a daily "closing" backup at the business-day cutoff (05:00). Configurable. |
| Method | `BACKUP DATABASE [FishRestaurant] TO DISK=@file WITH CHECKSUM, INIT` (compression is not available in Express) → `RESTORE VERIFYONLY FROM DISK=@file WITH CHECKSUM` → copy to an external drive or network share (if configured) → SHA-256 recorded. |
| Retention | 14 daily + 8 weekly + 12 monthly (configurable). Old files are pruned only after a newer verified backup exists. |
| Alerts | The dashboard tile "last successful backup"; a red banner if the last one is > 26 h old or the last attempt failed; a warning when the external drive is missing. |
| Restore | Maintenance tool on PC1 → choose a backup → requires that the Floor 2 app is closed → take a safety backup → `ALTER DATABASE … SET SINGLE_USER WITH ROLLBACK IMMEDIATE` → `RESTORE … WITH REPLACE` → `MULTI_USER` → schema check → record in `RestoreRecords`. |
| Documentation | `docs/deployment/backup-restore-guide.md` (Phase 11): an Arabic step-by-step guide for the owner, with screenshots. |
| Off-site | Recommended: weekly copy to a USB drive taken home, or a cloud-synced folder (owner's choice, Q-C3). |

## 9. Network recommendations for the owner (printed in the guide)
1. Give PC1 a **fixed IP**: a DHCP reservation in the router (preferred) or a static IP.
2. Connect both PCs **by cable** to the same router or switch if possible. Wi-Fi works but is a common source of interruptions.
3. Set PC1 to never sleep, and do not use "fast startup" (it causes stale network state). The Setup wizard offers to apply the power plan setting.
4. Put a small UPS on PC1 (it holds the database) and on the router. Sudden power loss is the biggest real-world data risk.

## 10. Installer logging
- Inno: `/LOG="%ProgramData%\FishRestaurant\logs\install-<date>.log"` is always enabled.
- Setup wizard: Serilog writes `setup-<date>.log`, with every command run, its exit code and the SQL error numbers.
- The SQL Express setup log path is captured and linked in the error message.
- The final summary screen has an «حفظ تقرير التثبيت» (save install report) button that zips the logs, without secrets.
