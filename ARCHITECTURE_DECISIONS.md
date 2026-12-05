# Architecture Decision Records

Format: Context → Decision → Consequences. Status values: *Proposed* (waiting for owner approval), *Accepted*, *Superseded*. The owner approved Phase 0, so ADR-001…015 were accepted on 2026-12-04.

---

### ADR-001 — Stack: C# / .NET 10 LTS / WPF / MVVM / EF Core / SQL Server Express
**Status:** Accepted · 2026-12-04
**Context:** The brief prescribes this stack. It is a Windows-only, LAN, 2-station deployment.
**Decision:** Keep it.
- WPF with CommunityToolkit.Mvvm.
- Generic Host for DI, configuration and logging.
- EF Core 10 Code-First with migrations.
- Self-contained win-x64 publish.

**Consequences:** No runtime prerequisite on the stations. The dev machine needs the .NET 10 SDK (currently it has only 9.0.301).

### ADR-002 — 2-tier: clients connect directly to SQL Server (no app server)
**Status:** Accepted
**Context:** Two stations on a LAN, and an owner who is not technical. An ASP.NET Core API on PC1 would centralize the rules and hide the DB credentials, but it adds a service to install, monitor, version and secure, plus a network protocol layer.
**Decision:**
- Desktop and Agent use the shared Application layer and talk to SQL Server directly.
- Cross-station coordination happens through DB constraints, transactions, rowversion and polling.

**Consequences:**
- (+) Fewer moving parts; one codebase for the rules; simpler upgrades.
- (−) The SQL credentials live on each station. Mitigated by DPAPI, a least-privilege role, DENY rules on ledgers and deletes, and the audit trail.
- (−) Polling instead of push.

**Revisit if:** more than 3 stations, remote/mobile access, or a stronger tamper-resistance requirement.

### ADR-003 — Modular monolith: modules are folders and namespaces, not assemblies
**Status:** Accepted
**Decision:** The 5 layer projects from the brief, with module folders inside each one. Cross-module calls go through application interfaces within one unit of work.
**Consequences:** Low ceremony. An architecture test enforces the layer rules. Modules can be split into assemblies later if needed.

### ADR-004 — Durable DB print queue + Station Agent Windows service on each PC
**Status:** Accepted · driven by D-04
**Context:** The kitchen printer is USB on PC2 and must receive Floor 1 tickets. Printing must not depend on the POS app being open. Print failures must never be silent.
**Decision:**
- The `PrintJobs` table is written in the same transaction as the business change (outbox).
- `FishRestaurant.StationAgent`, a .NET Worker hosted as a Windows service on each PC, claims the jobs for its local printers, renders them, sends them RAW, confirms through the spooler status, retries with backoff, and records every attempt.
- The agent also publishes a heartbeat and its local printer list. On PC1 it schedules backups.

**Consequences:** A 1 s polling delay (it can be cut with a local named-pipe nudge); one more service to install, which the installer handles; complete print history, retry and reprint. Rejected alternatives: Windows printer sharing (fragile, errors hidden); printing directly from the PC2 POS (breaks when the app is closed).

### ADR-005 — Database security model
**Status:** Accepted
**Decision:**
- Named instance `FISHPOS`, static port, firewall rule limited to LocalSubnet on the Private profile.
- App login `fishpos_app` in role `app_rw`:
  - no DDL;
  - DENY DELETE on financial tables;
  - DENY UPDATE on ledgers and history.
- Admin operations use Windows authentication (local Administrators) through Setup only. `sa` is disabled.
- Connection secret DPAPI LocalMachine in `%ProgramData%`.
- TLS `Encrypt=True;TrustServerCertificate=True` (self-signed). Optionally a pinned certificate later.
- Secondary pairing through a one-time code (no passwords typed or shipped).

**Consequences:** Reasonable protection for a private LAN. The known limitation is documented in the architecture §8.

### ADR-006 — Installer: Inno Setup + custom WPF Setup/Maintenance wizard
**Status:** Accepted
**Decision:** Inno Setup handles file copy, prerequisites, the service, shortcuts and uninstall. `FishRestaurant.Setup` (C# / WPF) handles SQL configuration, DB creation and migration, pairing, the 7-step diagnostics, printers, initial setup, upgrade backups and restore.
**Consequences:** The real EF migrations and diagnostics code are reused; the tool can be re-run as "Maintenance"; one installer exe with two modes. Rejected: WiX/MSI (high authoring cost; custom UI in C# requires a managed bootstrapper application).

### ADR-007 — Explicit orchestration in application services; no in-process event bus
**Status:** Accepted
**Decision:** A use case explicitly calls the other modules' application interfaces in order (sales → kitchen → inventory → printing → audit) inside one transaction.
**Consequences:** Readable, debuggable flows; transactional consistency by construction. Coupling between modules is visible in the constructor dependencies, which is acceptable at this size.

### ADR-008 — No MediatR; authorization demanded at the start of each application-service method
**Status:** Accepted
**Context:** MediatR is now under a commercial license, and the indirection brings little value here.
**Decision:** Plain application services. `IAuthorizationService.Demand(permission)` plus a station policy check is the first statement of each method. A reflection-based test checks that every public method of an `*Service` makes the check.
**Consequences:** Simple call stacks; the enforcement is checked by tests rather than by a pipeline.

### ADR-009 — Receipts rendered as raster (SkiaSharp + HarfBuzz) and sent as ESC/POS images
**Status:** Accepted · driven by D-01
**Context:** Arabic shaping and RTL are unreliable or unavailable in thermal printers' text modes.
**Decision:**
- Document model → custom layout → 1-bit raster at the printer's dot width → `GS v 0` + cut + drawer kick, sent RAW.
- Fallback mode: the same bitmap through the Windows driver (GDI).
- Embedded Cairo and Lalezar fonts.

**Consequences:** Pixel-perfect Arabic and the logo on any ESC/POS printer; golden-image tests. Raster data is larger than text, which is fine over USB. The printer's own fonts are not used.

### ADR-010 — Money and quantity types, rounding, time
**Status:** Accepted
**Decision:**
- Types: `decimal(18,2)` for money, `decimal(18,3)` for quantities and weight, `decimal(9,4)` for rates, `decimal(18,4)` for average cost.
- Rounding: AwayFromZero at 2 dp, at the line and total steps defined in BR-FIN-03.
- Time: UTC `datetime2(3)` + `BusinessDate` with a configurable cutoff; display in Africa/Cairo.

**Consequences:** Deterministic financial results; tests encode the rounding rules.

### ADR-011 — Every product has ≥ 1 variant; prices, recipes and order lines reference the variant
**Status:** Accepted
**Context:** The menu has bread-type and size variants with different prices.
**Decision:** A uniform `ProductVariant` level (a single hidden default variant for simple products).
**Consequences:** One code path for pricing and price history; slight extra join.

### ADR-012 — Inventory is a ledger; stock is changed only by atomic SQL with a movement row
**Status:** Accepted
**Decision:** `InventoryItems.QuantityOnHand` is updated only by `UPDATE … OUTPUT` inside the business transaction, together with an `InventoryMovements` row that holds the before, delta and after values. Negative stock is allowed but flagged (configurable).
**Consequences:** Exact under concurrency; fully auditable; reconciliation through stock counts.

### ADR-013 — Polling for cross-station freshness
**Status:** Accepted
**Decision:** Visible screens poll cheap indexed queries (table map 2–3 s, kitchen 3 s, dashboard 15 s, health 5–10 s). No SqlDependency/Service Broker or SignalR.
**Consequences:** Simple and robust; negligible load on Express.

### ADR-014 — No local offline database; draft carts persisted locally only as unsent work
**Status:** Accepted · per brief §5
**Decision:** When the DB is unreachable, financial commands are blocked. Unsent carts are kept as local draft files, and idempotency keys make resubmission safe.
**Consequences:** No split-brain financial data. During an outage, cashiers have to wait or write manual tickets. The owner should know this; a UPS and a wired LAN reduce the risk.

### ADR-015 — VAT is configured by the manager and snapshotted on each order
**Status:** Accepted (owner, 2026-12-04, D-05)
**Context:** The owner does not yet know whether VAT applies to the restaurant. It may become required after the system goes live.
**Decision:**
- The tax rules are settings (`Tax.*`, FR-SET-03): enabled, rate, inclusive or exclusive prices, name, registration number, and whether charges are taxed.
- Categories and products can be marked tax-exempt.
- Each order copies the settings when it is created (`TaxEnabled`, `TaxRatePercent`, `PricesIncludeTax`), and each line copies its exemption flag. Order totals are computed from that snapshot only.

**Consequences:**
- VAT can be turned on or off without a release.
- Historical receipts and reports stay correct after a change.
- ETA e-receipt integration remains a separate, open question (KI-005).

### ADR-016 — Test stack: xUnit v3 on Microsoft.Testing.Platform; Desktop strings generated from resx
**Status:** Accepted · 2026-12-05 (Phase 1)
**Context:** The .NET 10 SDK no longer runs Microsoft.Testing.Platform projects through VSTest. WPF's markup-compile pass cannot see a resx class generated by MSBuild.
**Decision:**
- `global.json` selects the Microsoft.Testing.Platform runner. Tests use xUnit v3, NSubstitute and Shouldly; no VSTest packages.
- `Strings.Designer.cs` is generated by `tools/generate-strings.js` and checked in.

**Consequences:** Run tests with `dotnet test --solution FishRestaurant.sln`. Regenerate the strings class after editing `Strings.resx`.

### ADR-017 — Catalog: prices on variants with append-only history; normalised names; seed only into an empty catalog
**Status:** Accepted · 2026-12-05 (Phase 2)
**Context:** A product can have sizes or bread types with different prices (sandwiches: بلدي/فرنساوي). Fish prices change every day. The owner must be able to see who changed a price and when. Arabic names are typed inconsistently (أ/ا، ة/ه، ى/ي).
**Decision:**
- Every product has at least one variant and exactly one default; the price lives on the variant. Variants and options are deactivated, never deleted, so old orders keep pointing at them.
- A price change appends to `ProductPriceHistory` (or `PreparationMethodPriceHistory`) and writes a `Price.Changed` audit row. The DB denies UPDATE and DELETE on the history tables and DELETE on the catalog tables.
- Price edits carry the row version, so two managers editing the same price at once get a conflict instead of a silent overwrite.
- Products store a normalised `SearchName`. Search and duplicate-name checks use `ArabicText.NormalizeForSearch`, not the SQL collation.
- The menu seed is an embedded JSON file. Setup imports it in one transaction, only when the Categories table is empty, so re-running Setup never overwrites the owner's edits.
- Items without a known price are imported inactive at price 0.

**Consequences:**
- Orders (Phase 3) snapshot the price, name and tax flag of the variant at sale time; later price changes never alter history.
- Re-seeding an existing database is a manual step (deliberately).
