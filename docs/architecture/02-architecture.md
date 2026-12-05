# 02 — System Architecture

Status: **Draft, waiting for owner review** · Related: [requirements](01-requirements-specification.md) · [printing](03-printing-strategy.md) · [design system](04-design-system.md) · [ERD](../database/erd.md) · [workflows](../workflows/workflows.md) · [deployment](../deployment/installer-and-deployment.md) · [ADRs](../../ARCHITECTURE_DECISIONS.md)

---

## 1. Big picture

```mermaid
flowchart LR
  subgraph PC1["PC1 — Floor 1 (Primary)"]
    APP1["FishRestaurant.Desktop<br/>(Floor 1 POS + Manager)"]
    AG1["Station Agent<br/>(Windows service)<br/>print worker + backups"]
    SQL[("SQL Server Express<br/>instance FISHPOS<br/>DB FishRestaurant")]
    P1[["Floor 1 receipt printer (USB)"]]
    BK[/"Backup folder + external drive / share"/]
  end
  subgraph PC2["PC2 — Floor 2 (Secondary)"]
    APP2["FishRestaurant.Desktop<br/>(Floor 2 POS)"]
    AG2["Station Agent<br/>(Windows service)<br/>print worker"]
    P2[["Floor 2 receipt printer (USB)"]]
    PK[["Kitchen printer (USB)"]]
  end
  APP1 -- "TDS 1433/TCP (local)" --> SQL
  AG1 --> SQL
  APP2 -- "TDS over LAN" --> SQL
  AG2 -- "TDS over LAN" --> SQL
  AG1 --> P1
  AG2 --> P2
  AG2 --> PK
  AG1 --> BK
```

**Communication model:** the desktop clients talk **directly to SQL Server** (2-tier). Every workstation process runs the same Application layer, so the business rules live in one codebase. The database is the single source of truth, and the only channel between the stations:

- **Commands** (create order, pay, ...) are SQL transactions.
- **Cross-station events** are rows in the database:
  - a print job that is queued;
  - a table that changed;
  - a heartbeat.
- **Workstations discover changes by polling** cheap, indexed queries (section 6).

There is no app server, no message broker and no SignalR. The trade-offs are in ADR-002.

## 2. Solution structure

```text
FishRestaurant.sln
src/
  FishRestaurant.Domain/            entities, value objects, domain services, domain errors. No dependencies.
  FishRestaurant.Application/       use cases (application services), DTOs, ports (interfaces), authorization, validation.
  FishRestaurant.Infrastructure/    EF Core DbContext + configurations + migrations, repositories, SQL (stock updates),
                                    printing (renderer + ESC/POS + spooler), backup, DPAPI secrets, clock, logging setup.
  FishRestaurant.Shared/            cross-cutting primitives with no business meaning: Result<T>, Error codes,
                                    Money/Quantity formatting helpers, constants shared by Desktop/Agent/Setup.
  FishRestaurant.Desktop/           WPF app (MVVM). Views, ViewModels, controls, theme, localization resources.
  FishRestaurant.StationAgent/      .NET Worker Service hosted as a Windows service: print worker, heartbeat,
                                    scheduled backups (primary only).                               ← added (ADR-004)
  FishRestaurant.Setup/             WPF setup and maintenance wizard: DB create/upgrade, connection diagnostics,
                                    printers, first manager, backup/restore. Run by the installer and
                                    from Start menu "Maintenance".                                  ← added (ADR-006)
tests/
  FishRestaurant.UnitTests/         domain + application (with fakes). Financial & payroll math is the priority.
  FishRestaurant.IntegrationTests/  real SQL Server (LocalDB/Express): migrations, constraints, concurrency, idempotency, print queue claim.
installer/
  bootstrapper/                     SQL Server Express silent-install configuration, prerequisite scripts.
  setup/                            Inno Setup script (.iss) producing FishRestaurantSetup.exe.
docs/ …
```

The brief's five projects are kept. Two more host projects are added:

- **StationAgent**, because printing to the USB kitchen printer has to work even when nobody has the Floor 2 POS open.
- **Setup**, so that database provisioning reuses the same C# and EF Core code instead of SQL scripts in the installer.

Both are thin hosts over Application and Infrastructure.

### Dependency rule

```mermaid
flowchart TB
  Desktop --> Application
  Desktop --> Infrastructure
  StationAgent --> Application
  StationAgent --> Infrastructure
  Setup --> Application
  Setup --> Infrastructure
  Infrastructure --> Application
  Application --> Domain
  Domain --> Shared
  Application --> Shared
  Infrastructure --> Shared
  Desktop --> Shared
```

- Host projects reference Infrastructure **only in their composition root** (`App.xaml.cs` / `Program.cs`) to register services. ViewModels depend on Application interfaces only. An architecture test (NetArchTest-style, using reflection) enforces this.
- The Domain has no EF Core attributes. Mapping uses Fluent API configurations in Infrastructure.

## 3. Modules (modular monolith)

Modules are **folders and namespaces inside each layer**, not separate assemblies. With one developer team and one database, separate assemblies would only add ceremony.

| Module | Responsibility | Main aggregates |
|--------|----------------|-----------------|
| **Identity** | Users, roles, permissions, login sessions, manager override | User, Role |
| **Stations** | Workstation registry, station type, agent heartbeat | Workstation |
| **Configuration** | Typed settings, restaurant profile, business-day cutoff | ApplicationSetting |
| **Catalog** | Categories, products, variants, options, price history, cooking methods, recipes | Category, Product, CookingMethod, Recipe |
| **Sales** | Orders, lines, discounts, charges, tables, customers, numbering | Order, DiningTable, Customer |
| **Payments** | Payments, refunds, cash sessions, cash movements | Payment, CashSession |
| **Kitchen** | Kitchen tickets, routing rules, prep status | KitchenTicket |
| **Printing** | Print jobs, attempts, printer configs, receipt/ticket rendering | PrintJob, PrinterConfiguration |
| **Inventory** | Items, movements, receipts, suppliers, counts, adjustments | InventoryItem, StockReceipt, StockCount |
| **Delivery** | Drivers, assignments, settlements, commission rules | DeliveryDriver, DeliveryAssignment, DriverSettlement |
| **Workforce** | Employees, schedules, attendance, leave, payroll | Employee, AttendanceRecord, PayrollRun |
| **Reporting** | Read-only queries and exports (no writes) | — |
| **Maintenance** | Backup/restore, schema version, diagnostics | BackupRecord |
| **Audit** | Audit writer (used by everyone) | AuditLog |

### Module dependency diagram

```mermaid
flowchart LR
  Identity
  Stations --> Configuration
  Catalog --> Inventory
  Sales --> Catalog
  Sales --> Stations
  Sales --> Kitchen
  Sales --> Inventory
  Payments --> Sales
  Kitchen --> Printing
  Payments --> Printing
  Delivery --> Sales
  Delivery --> Payments
  Workforce --> Identity
  Reporting -.reads.-> Sales & Payments & Inventory & Delivery & Workforce & Kitchen
  Maintenance --> Configuration
  Audit
  Identity --> Audit
  Sales --> Audit
  Payments --> Audit
  Inventory --> Audit
  Workforce --> Audit
  Catalog --> Audit
```

- Cross-module calls go through **application service interfaces** inside one transaction (a shared `DbContext` unit of work).
- There is no internal message bus and there are no "domain event handlers in other modules". Instead, the application service orchestrates explicitly. Example: `SubmitOrder` calls `Kitchen.CreateTickets`, `Inventory.Deduct` and `Printing.Enqueue`, in that order, in one transaction.

  This keeps the flow readable and debuggable (ADR-007).

## 4. Layer responsibilities and patterns

### Domain
- Entities with behaviour and invariants. Examples:
  - `Order.AddLine()` and `Order.SendToKitchen()`;
  - `Order.ApplyDiscount(…)` checks the cap;
  - `Payment.ConfirmInstaPay(user, clock)`.
- Pure domain services:
  - `OrderTotalsCalculator`;
  - `PayrollCalculator`;
  - `BusinessDateResolver`;
  - `CashSessionReconciler`;
  - `KitchenRoutingPolicy`.

  They take inputs, return results, and have no IO.
- Value objects: `Money` (decimal, 2 dp, EGP), `Quantity` (decimal, 3 dp + unit), `Percentage`, `BusinessDate`.
- Domain errors are typed. No exceptions are used for business validation; methods return `Result`. Exceptions are only for bugs and infrastructure faults.

### Application
- One **application service per use-case group**, for example `OrderService.SubmitAsync(cmd)` and `PaymentService.ConfirmInstaPayAsync(cmd)`. Each method does the following, in order:
  1. `authorization.Demand(Permission.X)`, plus a station check (FR-IAM-03/04);
  2. validate the command (FluentValidation);
  3. load aggregates;
  4. call the domain;
  5. persist in one transaction (`IUnitOfWork.ExecuteInTransactionAsync`, wrapped in the retrying execution strategy);
  6. write the audit record in the same transaction;
  7. enqueue print jobs in the same transaction (outbox);
  8. return a DTO or `Result`.
- **No MediatR.** The license changed and the indirection is not needed. A small test suite checks that every public application-service method calls `Demand` (ADR-008).
- Ports, implemented in Infrastructure:
  - `IClock`;
  - `ICurrentUser` / `ICurrentStation`;
  - `IUnitOfWork`;
  - repositories (only for aggregates; queries use read services);
  - `IStockLedger`;
  - `IPrintQueue`;
  - `IReceiptRenderer`;
  - `IBackupService`;
  - `IPasswordHasher`;
  - `ISecretProtector`.

### Infrastructure
- EF Core 10 with SQL Server:
  - `AppDbContext` uses Fluent configurations;
  - a `rowversion` concurrency token on Order, DiningTable, Product, InventoryItem, CashSession, PayrollRun and settings;
  - an `ExecutionStrategy` with retry on transient errors.
- **Raw SQL is used only where atomicity requires it**, always parameterised:
  - stock decrement with `OUTPUT`;
  - number sequences;
  - print-job claim with `UPDLOCK, READPAST, ROWLOCK`.
- Reporting queries: EF projections with `AsNoTracking`. Heavy aggregations can move to SQL views mapped as keyless entities.
- Printing: SkiaSharp + HarfBuzzSharp render the receipt to a 1-bit raster. An ESC/POS encoder builds the bytes, and the Win32 spooler sends them RAW. See [printing](03-printing-strategy.md).
- Secrets: DPAPI (`ProtectedData`, `DataProtectionScope.LocalMachine`) with additional entropy.

### Desktop (WPF)
- MVVM with **CommunityToolkit.Mvvm** (`ObservableObject`, `RelayCommand`, `AsyncRelayCommand`, source generators).
- Hosting: `Microsoft.Extensions.Hosting` generic host inside `App`. It provides DI, configuration, logging, and hosted services such as the polling coordinator and connection monitor.
- Navigation: a small `INavigationService` with view-model-first navigation. Views are resolved through DataTemplates. Shell regions: header (station, user, cash session, connection), content, and a toast/notification area.
- Long operations are `async`, with busy overlays, and commands are disabled while running. That prevents double clicks, together with the idempotency keys.
- Localization: `Resources/Strings.ar.resx` (default) + `Strings.en.resx` (future), bound through a markup extension. `FlowDirection=RightToLeft` is set on the root.

## 5. Data consistency and concurrency

| Concern | Mechanism |
|---------|-----------|
| One open order per table | `IsOpen bit` on Orders + filtered unique index `UX_Orders_Table_Open (TableId) WHERE IsOpen = 1 AND TableId IS NOT NULL`. |
| One open cash session per station | Filtered unique index `(WorkstationId) WHERE ClosedAt IS NULL`. |
| One open attendance per employee | Filtered unique index `(EmployeeId) WHERE ClockOutUtc IS NULL AND IsVoided = 0`. |
| Two cashiers edit the same order | `rowversion` → `DbUpdateConcurrencyException` → the user gets «تم تعديل الطلب من محطة أخرى — تم تحديث البيانات» (the order was changed from another station — the data has been refreshed). The pending change is re-applied on top of the fresh state, or the user is asked to retry. |
| Duplicate submit / pay on retry | `IdempotencyKey uniqueidentifier` unique index on Orders (submit), KitchenTickets (send round), Payments, Refunds, and CashSession close. The service first looks up the key and returns the existing result if it finds one. |
| Stock under concurrent sales | Atomic `UPDATE … OUTPUT` in the same transaction, with a movement row carrying the previous and new qty taken from the `OUTPUT`. |
| Gap-free daily display numbers | A `NumberSequences (Name, BusinessDate, LastValue)` row incremented with `UPDATE … SET LastValue = LastValue + 1 OUTPUT inserted.LastValue` inside the transaction. A rolled-back transaction does not use up a number. |
| Order + kitchen ticket + print job + stock + audit | One DB transaction (outbox). Printing happens later in the agent. |
| Isolation level | `READ COMMITTED SNAPSHOT` enabled on the DB, so readers (dashboards, polling) never block writers. Writes that must serialize use explicit locks (`UPDLOCK`) or atomic updates. |

## 6. Cross-station change propagation (polling)

| Screen | Query | Interval |
|--------|-------|----------|
| Floor 2 table map | `SELECT TableId, status-projection, total, customer, openedAt FROM vw_TableStatus` | 2–3 s while visible |
| Pending InstaPay panel | Payments where `Status = Pending` for the station | 5 s |
| Kitchen monitor | Open kitchen tickets + latest print status | 3 s |
| Manager dashboard | Aggregates for the business date | 15 s |
| Printer / agent health banner | `Workstations.AgentHeartbeatUtc`, failed print jobs count | 10 s |
| Connection monitor | `SELECT 1` (only when idle, otherwise any successful call counts) | 5 s |

- Polling runs only for the visible screen. It is paused while the window is minimized or locked. The load on SQL Server Express is trivial: a few indexed queries per second in total.
- A `DataVersion` table (one row per area, bumped by writers) can make polls even cheaper later if needed. It is not needed for v1.

## 7. Network failure behaviour (no silent local DB)

```mermaid
stateDiagram-v2
  [*] --> Online
  Online --> Degraded: transient error (retrying)
  Degraded --> Online: retry succeeded
  Degraded --> Offline: retries exhausted / heartbeat fails
  Offline --> Online: heartbeat succeeds + schema check ok
  state Offline {
    [*] --> Blocking
    Blocking: Red banner «انقطع الاتصال بالخادم»
    Blocking: Financial/stock commands disabled
    Blocking: Cart kept (memory + local draft file)
  }
```

- **The draft cart is not a financial record.** It is the cashier's unsent work, kept in a local file so a crash doesn't lose it. Nothing is ever committed locally. When the connection returns, the cashier reviews the draft and presses submit. The submit uses the draft's idempotency key, so it is safe even if the earlier attempt actually reached the server.
- If a command's outcome is **unknown** (the connection dropped mid-commit), the UI shows «جاري التحقق…» (checking…). After reconnecting it asks the server by idempotency key before letting the cashier retry.

## 8. Security architecture

- **Authentication:** username + password (PBKDF2 via ASP.NET Core Identity v3 format: HMAC-SHA512, 100,000 iterations, random salt), with lockout after N failed attempts. The manager override uses the manager's PIN (hashed) or password.
- **Authorization:** permission constants in code (`Permissions.Orders.Cancel`, …), roles mapped to permissions in the DB (seeded, editable later), and `Demand()` at the start of every use case. Station-type checks are part of the policy.
- **Database principals:**
  - `fishpos_app`: a SQL login, used by Desktop and Agent. It is a member of the custom role `app_rw`, which can SELECT/INSERT/UPDATE on business tables and EXECUTE.
    - **DENY DELETE** on financial and ledger tables;
    - **DENY UPDATE** on `AuditLogs`, `InventoryMovements`, `PaymentTransactions`, `OrderStatusHistory` and `PrintJobAttempts`;
    - no DDL.
  - `fishpos_admin`: only Setup uses it (on PC1, via Windows authentication as a local administrator). It is needed for migrations, backup and restore.
  - `sa` is disabled after setup.
- **Secrets:** the station's connection secret is encrypted with DPAPI (LocalMachine) in `%ProgramData%\FishRestaurant\station.json`, and the folder ACL grants read access to Users only (no write).
- **Transport:** `Encrypt=True;TrustServerCertificate=True` with SQL Server's self-signed certificate. This protects the traffic from passive sniffing on the LAN. It does not authenticate the server; that is acceptable on a private restaurant LAN and documented in ADR-005. Phase 11 can upgrade it to a certificate generated by Setup and pinned via thumbprint.
- **Honest limitation:** in a 2-tier design, anyone who extracts the app's SQL credentials from a station can bypass application-layer rules. The mitigations:
  - DPAPI plus non-admin Windows accounts for cashiers;
  - DB-level DENY rules on deletes and ledger updates;
  - an audit trail;
  - a nightly integrity check job that compares cash-session totals to payments.

  If the restaurant ever needs stronger guarantees, move to an app-server tier (ADR-002, revisit criteria).

## 9. Logging and diagnostics

- Serilog writes rolling files per process (`desktop-*.log`, `agent-*.log`, `setup-*.log`) in `%ProgramData%\FishRestaurant\logs`. Every entry carries the station, user and correlation id.
- Every application-service call gets a log scope with its correlation id. Failures log the full exception, while users see an Arabic message plus the error code (for example `ERR-PAY-007`) that support can find in the log.
- Global handlers: `DispatcherUnhandledException`, `TaskScheduler.UnobservedTaskException` and `AppDomain.UnhandledException`. They log, show a friendly message, and never swallow the exception silently.
- "Diagnostics" screen (manager):
  - DB connection, schema version and latency;
  - agent heartbeats per station;
  - print queue (queued, failed);
  - last backup;
  - disk space;
  - an "Export diagnostics bundle" button (zips the logs plus config without secrets).

## 10. Schema versioning and compatibility

- EF Core migrations are the schema source of truth. A `SchemaInfo` table stores `SchemaVersion` (int, bumped by each release that changes the schema), `MinAppVersion`, and the last migration id.
- At startup, Desktop and Agent check that `SchemaVersion` falls within their supported range. If it doesn't, they block with a clear message (EC-12) and do nothing else.
- **Migrations are never applied by Desktop or Agent.** Only Setup applies them, on PC1, after a verified backup (see [deployment](../deployment/installer-and-deployment.md)).

## 11. Key libraries (all checked for licenses suitable for commercial use)

| Purpose | Library | License note |
|---------|---------|--------------|
| MVVM | CommunityToolkit.Mvvm | MIT |
| Host / DI / config / logging abstractions | Microsoft.Extensions.* | MIT |
| ORM | Microsoft.EntityFrameworkCore.SqlServer 10.x | MIT |
| Logging | Serilog (+ File sink) | Apache-2.0 |
| Validation | FluentValidation | Apache-2.0 |
| Password hashing | Microsoft.Extensions.Identity.Core (`PasswordHasher<T>`) | MIT |
| Receipt rendering | SkiaSharp + SkiaSharp.HarfBuzz | MIT |
| Excel export | ClosedXML | MIT |
| PDF export | QuestPDF | Community license is free under USD 1M annual revenue. **Confirm eligibility** (Q-C4). Alternative: PDFsharp/MigraDoc (MIT), with weaker Arabic shaping. |
| Charts | LiveChartsCore.SkiaSharpView.WPF | MIT |
| Tests | xUnit, NSubstitute, **Shouldly** (FluentAssertions v8 is no longer free for commercial use) | BSD/MIT |
| Installer | Inno Setup 6 | Free for commercial use |
| Windows service hosting | Microsoft.Extensions.Hosting.WindowsServices | MIT |

Versions are pinned in `Directory.Packages.props` (central package management) in Phase 1.

## 12. Development environment constraints observed (dev PC, 2026-12-04)
- The .NET **9** SDK (9.0.301) is installed, but **.NET 10 SDK is not**. Install the .NET 10 SDK before Phase 1.
- SQL Server (default instance `MSSQLSERVER`) and LocalDB are present. They are good enough for integration tests.
- Git 2.41 is installed. **The project folder is not a git repository yet.** I recommend `git init` at the start of Phase 1.
- Inno Setup is not installed. It is needed in Phase 11 (or earlier, for the Phase 4 two-PC smoke test).
