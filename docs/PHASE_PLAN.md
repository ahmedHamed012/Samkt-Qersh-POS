# Phase-by-Phase Execution Plan

Status: **Draft, waiting for owner review**. Every phase follows the workflow in brief §25:

- **Start:** review the previous phase → review the architecture → list the dependencies → list the tasks → list the affected entities → write the acceptance criteria.
- **End:** build → run the tests → fix critical issues → review → update the docs, `PROJECT_PROGRESS.md` and `KNOWN_ISSUES.md` → report.
- **No phase starts with unresolved critical issues.**

## Proposed changes to the brief's roadmap (please approve)

| # | Change | Why |
|---|--------|-----|
| R-1 | **Cash sessions move from Phase 8 to Phase 4.** Attendance stays in Phase 8. | Every payment must belong to a cash session (FR-PAY-06). Retrofitting that later would mean rewriting payment code and data. |
| R-2 | **The Station Agent and print queue are built in Phase 4** (the brief puts printing there too). Phase 5 adds kitchen statuses and monitoring on top. | The kitchen printer is on PC2 (D-04), so even the first kitchen ticket needs the queue. |
| R-3 | **A minimal Setup tool in Phase 1** (create/migrate DB, write `station.json`, first manager). Phase 11 turns it into the full installer. | Developers and testers need repeatable DB provisioning from day one, and the same code becomes the installer core. |
| R-4 | **Two-PC smoke test at the end of Phase 4**, not only in Phase 12. | Network, concurrency and the kitchen printer on PC2 are the riskiest parts. Finding problems early is cheaper. |
| R-5 | **Optional pilot milestone after Phase 6** (POS + payments + printing + kitchen + inventory + basic installer). The owner can start using it in real operation while HR, payroll and reports continue. | Earlier business value and real feedback. **Requires a pilot installer**, i.e. part of Phase 11 done early. Decide later. |

Rough effort sizes (one experienced developer, including tests and docs) are shown for planning only: S ≈ 1 week, M ≈ 2 weeks, L ≈ 3+ weeks.

---

## Phase 0: Requirements and architecture ✅ (this delivery, waiting for approval)
Deliverables:
- [requirements](architecture/01-requirements-specification.md)
- [architecture](architecture/02-architecture.md)
- [printing](architecture/03-printing-strategy.md)
- [design system](architecture/04-design-system.md)
- [ERD](database/erd.md)
- [workflows](workflows/workflows.md)
- [installer](deployment/installer-and-deployment.md)
- this plan
- [open questions](OPEN_QUESTIONS.md)
- the root tracking files

## Phase 1: Foundation and authentication (M)
- **Objectives:** a running WPF shell connected to SQL Server; login; permissions enforced; workstation recognized.
- **Tasks:**
  - **Repository and solution:** `git init`; solution + 7 projects + 2 test projects; `Directory.Build.props` (nullable, warnings as errors, analyzers); `Directory.Packages.props`; `.editorconfig`.
  - **Hosting and logging:** generic host in WPF; DI; Serilog; global exception handlers; `IClock`; `BusinessDateResolver`.
  - **Database:** EF Core `AppDbContext`; conventions (decimal precision, UTC converter, rowversion); retrying execution strategy; initial migration.
  - **Identity and authorization:** `PasswordHasher`; login; lockout; `UserSessions`; `Demand()` authorization + station policy; permission constants + seeding.
  - **Settings:** typed `ApplicationSettings` service; `station.json` + DPAPI `ISecretProtector`; schema version check at startup.
  - **Shell:** themes/tokens, RTL, Arabic resources, header (user, station, connection), navigation, connection monitor + banner, lock screen.
  - **Minimal Setup tool (R-3):** create DB, migrate, create app login/role, register station, create the first manager.
- **DB:** Users, Roles, Permissions, UserRoles, RolePermissions, UserSessions, Workstations, ApplicationSettings, SchemaInfo, NumberSequences, AuditLogs, BinaryAssets.
- **UI:** login, shell (Floor 1 / Floor 2 / Manager home placeholders), users & roles management (basic), settings → restaurant profile.
- **Rules:** FR-IAM-01…07, BR-TIME-01/02, NFR-REL-01 (banner), NFR-SEC-01.
- **Acceptance:**
  - The app starts.
  - The manager and cashiers log in; wrong password → lockout after N attempts.
  - A cashier calling a manager service **directly** (test) is rejected.
  - A Floor 2 station refuses Floor 1 use cases.
  - Stopping SQL shows the banner within 5 s, and it recovers when SQL is back.
  - A schema mismatch blocks startup.
- **Tests:**
  - **Unit:** hashing, authorization policy, business date resolver.
  - **Integration:** migrations apply on an empty DB; filtered indexes exist; app role DENY rules work.
  - **Architecture:** layer references.
- **Docs:** dev setup guide (`docs/development.md`), ADR updates.

## Phase 2: Catalog and pricing (M)
- **Tasks:**
  - **Catalog management:** categories; products with a default variant; variants; option groups and options; preparation methods (cleaning, marinating, cooking) with fixed fees (D-02); activation/deactivation.
  - **Pricing:** price history for variants and preparation fees; the **daily fish price screen** (bulk edit, FR-CAT-06).
  - **Product data:** product images (optional, stored in `BinaryAssets`); a menu **seed file transcribed from the menu photos**, which the owner verifies (FR-CAT-10); Arabic search normalisation.
- **DB:** Categories, Products, ProductVariants, ProductPriceHistory, OptionGroups, Options, ProductOptionGroupLinks, PreparationMethods (+ price history).
- **UI:** manager catalog screens (light theme), daily price grid.
- **Acceptance:**
  - Create, edit and deactivate categories and products.
  - Changing a price writes history and an audit row.
  - Deactivated items disappear from the POS but stay in history.
  - The seed imports the full menu.
- **Tests:** price history immutability; channel visibility; Arabic search normalisation.

## Phase 3: Core POS and orders (L)
- **Tasks:**
  - **Order domain:** `Order` aggregate + `OrderTotalsCalculator` (exhaustive tests); NumberSequences (daily display no); idempotency keys; rowversion handling and the "changed by another station" UX.
  - **Floor 1 POS:** Raw Fish tab (weight keypad, preparation selector, cooking charges A-02); Takeaway tab (variants/options/notes/qty); delivery flag + customer/address capture (driver assignment comes in Phase 7).
  - **Floor 2 POS:** table zones and tables management; table map with derived status + polling; order screen with rounds; move/merge table.
  - **Order operations:** discounts with limit + manager override dialog; charges; cancel/void with reasons and permissions; customer lookup by phone; local draft persistence for unsent carts.
- **DB:** TableZones, DiningTables, Customers, Orders, OrderLines, OrderLineOptions, OrderDiscounts, OrderCharges, OrderStatusHistory.
- **Acceptance:**
  - 1.250 kg × 250.00 = 312.50 is stored exactly.
  - Takeaway and dine-in orders work end to end, without payment yet.
  - **Two instances on two machines (or two processes) share one DB.** Double-opening a table is prevented.
  - A price change after ordering doesn't change existing lines.
  - An app crash with an unsent cart → the draft is restored.
- **Tests:**
  - Totals calculator: rounding, discount caps, percentage charges, voids.
  - Concurrency integration test: 2 contexts open the same table → exactly 1 succeeds.
  - Idempotent submit.

## Phase 4: Payments, cash sessions, receipt printing and the Station Agent (L)
- **Tasks:**
  - **Tax settings (D-05):** `Tax.*` settings screen and tax snapshot on orders; tax-exempt flag on categories and products (the flag can ship in Phase 2).
  - **Payments:** Cash (tendered/change); InstaPay pending → explicit confirm/cancel; split payment; pending-confirmations panel.
  - **Cash sessions (R-1):** open, movements, close, Z report.
  - **Refunds:** manager-authorized refunds, with the stock action deferred until Phase 6.
  - **Printing core (R-2):** PrinterConfigurations; PrintJobs/Attempts; the **StationAgent Windows service** (claim, render, send RAW, confirm via spooler, retry, stale-claim recovery, heartbeat, printer list publishing); SkiaSharp+HarfBuzz renderer (receipt, pre-bill, kitchen ticket basic, test page; 58/80 mm); ESC/POS raster encoder; WindowsDriver fallback mode.
  - **Printer management:** printer settings screen with remote host selection and live test print; reprint with the COPY banner; failed-prints list; redirect fallback.
  - **Two-PC smoke test (R-4)** with the owner's real printers.
- **DB:** Payments, PaymentTransactions, Refunds, RefundLines, CashSessions, CashMovements, ExpenseCategories, PrinterConfigurations, PrintJobs, PrintJobAttempts, KitchenTickets (basic), KitchenTicketLines.
- **Acceptance:**
  - Cash recorded with the correct change.
  - Pending InstaPay **never** appears in collected totals until it is confirmed.
  - The kitchen ticket from Floor 1 prints on the PC2 USB printer with the Floor 2 app closed.
  - Unplugging the kitchen printer → job Failed + banner, then reprint works.
  - A cash session closes with the correct expected cash.
  - Arabic receipts print correctly on 58 and 80 mm.
  - Turning VAT on in the tax settings (D-05) affects only new orders. Receipts show the tax line and the registration number, and with tax-inclusive prices the total is unchanged.
- **Tests:**
  - Tax calculation (inclusive and exclusive, exempt lines, a discount spread pro rata, taxable charges, rounding); payment state machine; expected cash formula; idempotent pay; print queue claim under concurrency (two agents never print the same job).
  - Renderer golden images.
  - ESC/POS encoder byte tests.

## Phase 5: Kitchen management (S)
- **Tasks:** kitchen routing policy (complete); Additional and Void tickets; ticket status lifecycle + history; auto-complete on order close; kitchen monitoring screen (age, status, print status, reprint); stale kitchen job policy.
- **DB:** KitchenTicketStatusHistory (+ any refinements).
- **Acceptance:**
  - Indoor, takeaway, delivery and raw-fish-prep tickets route correctly.
  - Raw fish without preparation produces no ticket.
  - Round 2 prints only the new items.
  - Failed prints can be retried.
- **Tests:** routing matrix (table-driven); round numbering; void ticket content.

## Phase 6: Inventory (L)
- **Tasks:**
  - **Stock in:** inventory items and categories; suppliers; stock receipts (draft → confirm) with moving average cost.
  - **Stock out:** recipes per variant (raw fish 1:1); **atomic deduction** at stock-commit points; void/cancel/refund stock decisions.
  - **Corrections:** waste and adjustments with reasons; stock counts.
  - **Monitoring:** inventory dashboard (low/out of stock, value); movement history and investigation screen; negative stock policy.
- **DB:** InventoryCategories, InventoryItems, InventoryMovements, Suppliers, StockReceipts, StockReceiptLines, StockCounts, StockCountLines, Recipes, RecipeLines.
- **Acceptance:**
  - 50.000 − 1.200 = 48.800 kg with a traceable movement.
  - Meals deduct their configured ingredients.
  - Adjustments require a reason.
  - **Concurrency test:** 50 parallel sales from 2 connections → the final quantity is exact, and the ledger sum equals the on-hand quantity.
- **Tests:** average cost math; ledger invariant; concurrent deduction integration test.
- ➜ **Possible pilot milestone (R-5).**

## Phase 7: Delivery (M)
- **Tasks:** drivers; commission rules; assignment and status flow; COD payments in driver custody; settlements (expected, handed over, difference); settlement slip print; daily/monthly driver summaries.
- **DB:** DeliveryDrivers, DriverCommissionRules, DeliveryAssignments, DriverSettlements.
- **Acceptance:**
  - Driver cash never appears in cashier cash sessions.
  - Settlement differences are recorded.
  - Summaries match the assignments.
- **Tests:** commission calculation; settlement math; status transitions.

## Phase 8: Employees, attendance and shift views (M)
- **Tasks:**
  - **Employees:** profiles + schedules; attendance PIN.
  - **Attendance:** the attendance screen reachable from login; start/end shift with duplicate protection; overnight shifts; `MissingClockOut` flagging (Agent job); manager corrections with history; leave records; attendance reports.
  - **Shift views:** manager review of cash sessions (comparison view; sessions were built in Phase 4).
- **DB:** Employees, EmployeeSchedules, AttendanceRecords, AttendanceCorrections, LeaveRecords.
- **Acceptance:**
  - **Logout does not end attendance or the cash session.**
  - Worked hours are correct across midnight.
  - Corrections keep the original values.
- **Tests:** duration and overnight calculations; filtered unique index; correction audit.

## Phase 9: Payroll (M)
- **Tasks:** payroll policies; period calculation (start-day clamp); `PayrollCalculator` (pure, line items + formula text); runs (draft, approve, paid); adjustments, advances and bonuses; breakdown screen; payroll report/slip print or PDF.
- **DB:** PayrollPolicies, PayrollRuns, PayrollRecords, PayrollRecordLines, PayrollAdjustments.
- **Acceptance:**
  - The manager can inspect every component.
  - Approved records cannot change.
  - Corrections only go through adjustments.
- **Tests:** extensive calculator cases (period boundaries, Feb/31 clamp, leave exhaustion, missing hours tolerance, rounding).

## Phase 10: Reports and analytics (M–L)
- **Tasks:**
  - **Report engine:** shared date-filter component (business dates); report query services (read-only, AsNoTracking/views).
  - **Reports:** sales, payments, by type, by cashier (incl. hours from attendance), products (kg aggregation), inventory, drivers, attendance, payroll, financial summary (sales vs collections vs expenses), estimated gross margin.
  - **Exports:** Excel (ClosedXML), PDF (QuestPDF RTL), CSV (UTF-8 BOM).
  - **Dashboard:** manager dashboard tiles with drill-down.
- **Acceptance:**
  - Report totals reconcile with transaction tables (automated reconciliation tests).
  - Pending InstaPay is excluded from collections.
  - Arabic exports open correctly in Excel and PDF readers.
- **Tests:** seeded-scenario report tests (known dataset → exact expected numbers).

## Phase 11: Installer and deployment (L)
- **Tasks:**
  - **Installer:** Inno Setup script (online and full variants); prerequisite checks; SQL Express silent install + TCP/port/firewall; Setup wizard complete (primary/secondary, pairing, 7-step diagnostics, printers, initial setup).
  - **Upgrade/uninstall:** upgrade flow with verified backup; uninstall keeping data.
  - **Backup/restore:** scheduler in the PC1 agent; retention; external copy; restore tool; Arabic owner guide.
  - **Code signing** (certificate needed, Q-C5).
- **Acceptance:**
  - Clean install on two fresh Windows VMs/PCs works with no manual steps.
  - Upgrade from the previous version keeps the data.
  - Uninstall keeps the DB.
  - A deliberately broken network shows the right diagnostic message for each failure type (IP, port, service, firewall, credentials, DB, schema).

## Phase 12: Testing and production readiness (M)
- **Tasks:** full regression (unit + integration); a scripted **two-PC end-to-end test day** (open sessions, both floors selling, kitchen, InstaPay, refunds, delivery, closing, backup); network pull-the-cable tests; printer failure tests; power-loss test on PC1 (UPS recommended); upgrade and restore drills; performance check with 1 year of synthetic data; security review; owner training material (Arabic quick guides per role); go-live checklist; hypercare plan.
- **Acceptance:** zero open critical or high issues; the owner signs off the test day; backups verified off-site.

---

## Cross-cutting test strategy
- **Unit (fast, no DB):** every calculation (totals, payroll, cash expected, commission, average cost, business date), state machines, routing, authorization.
- **Integration (real SQL Server via LocalDB/Express):** migrations, constraints, filtered indexes, DENY rules, concurrency (parallel contexts), idempotency, print-queue claiming, stock ledger invariants.
- **Golden-image tests** for printed documents.
- **Manual/E2E checklists** per phase, stored in `docs/workflows/test-scripts/`.
- **CI:** a GitHub Actions workflow (if the repo is hosted) running build + unit + integration tests on Windows with SQL Server.
