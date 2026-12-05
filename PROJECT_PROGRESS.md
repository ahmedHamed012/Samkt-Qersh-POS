# Project Progress

| Phase | Name | Status |
|-------|------|--------|
| 0 | Requirements & architecture | ✅ Approved by the owner 2026-12-04 |
| 1 | Foundation & authentication | ✅ Approved by the owner 2026-12-05 |
| 2 | Catalog & pricing | ✅ Implemented 2026-12-05 — waiting for owner review |
| 3 | Core POS & orders | ⬜ |
| 4 | Payments, cash sessions, printing, Station Agent | ⬜ |
| 5 | Kitchen management | ⬜ |
| 6 | Inventory | ⬜ (possible pilot milestone after this) |
| 7 | Delivery | ⬜ |
| 8 | Employees & attendance | ⬜ |
| 9 | Payroll | ⬜ |
| 10 | Reports & analytics | ⬜ |
| 11 | Installer & deployment | ⬜ |
| 12 | Testing & production readiness | ⬜ |

## Phase 0 checklist
- [x] Inspect the repository: empty except the `menu/` photos; not a git repo.
- [x] Identify dev environment constraints: .NET 9 SDK only (needs .NET 10 SDK), SQL Server + LocalDB present, no Inno Setup.
- [x] Review the menu design and branding → [design system](docs/architecture/04-design-system.md).
- [x] Get the blocking decisions from the owner (D-01 … D-04).
- [x] Requirements specification → [docs/architecture/01-requirements-specification.md](docs/architecture/01-requirements-specification.md)
- [x] Architecture, module dependency diagram, workstation communication → [docs/architecture/02-architecture.md](docs/architecture/02-architecture.md)
- [x] Printer integration strategy → [docs/architecture/03-printing-strategy.md](docs/architecture/03-printing-strategy.md)
- [x] Database ERD + deployment strategy → [docs/database/erd.md](docs/database/erd.md)
- [x] Main workflows and state machines → [docs/workflows/workflows.md](docs/workflows/workflows.md)
- [x] Installer architecture → [docs/deployment/installer-and-deployment.md](docs/deployment/installer-and-deployment.md)
- [x] Phase plan → [docs/PHASE_PLAN.md](docs/PHASE_PLAN.md)
- [x] Open questions and assumptions → [docs/OPEN_QUESTIONS.md](docs/OPEN_QUESTIONS.md)
- [x] ADRs → [ARCHITECTURE_DECISIONS.md](ARCHITECTURE_DECISIONS.md)
- [x] Owner review and approval of the Phase 0 deliverables, including the roadmap changes R-1…R-5 (2026-12-04)
- [ ] Answers to the priority-A open questions (Q-A1…Q-A7). Can arrive during Phase 1. VAT part of Q-A1 resolved: manager-configurable (D-05, ADR-015); service charge and ETA e-receipt still open.

## Phase 1 checklist (2026-12-05)
- [x] .NET 10 SDK installed; `git init` (nothing committed yet); `global.json`, `Directory.Build.props` (nullable, warnings as errors, analyzers), `Directory.Packages.props`, `.editorconfig`.
- [x] Solution with 7 projects + 2 test projects ([development guide](docs/development.md)).
- [x] Hosting and logging: generic host in WPF, DI, Serilog rolling files, global exception handlers, `IClock`, `BusinessDateResolver` + `IBusinessCalendar`.
- [x] Database: `AppDbContext` (decimal/UTC/rowversion conventions, Arabic_100_CI_AI collation, retrying strategy), migration `InitialFoundation`, READ_COMMITTED_SNAPSHOT.
- [x] Identity: PBKDF2 hashing, login, lockout, `UserSessions` (one open per station), logout that ends only the login session, idle lock + unlock, own-password change, manager override verification (FR-IAM-05).
- [x] Authorization: permission constants seeded from code, Manager/Cashier roles, `Demand()` + station policy (D-03).
- [x] Settings: typed `ApplicationSettings` (restaurant profile, security, business day, **VAT keys from D-05**), audited changes; `station.json` with DPAPI-protected secret; schema version check at startup.
- [x] Shell (RTL, brand tokens): login, header, navigation by permission, offline banner, lock screen, home placeholders, users & roles management, restaurant settings, change password.
- [x] Minimal Setup tool (R-3): checks the server, creates or upgrades the DB, creates the `app_rw` role + DENY rules + `fishpos_app` login, registers the station, writes `station.json`, creates the first manager.
- [x] Station Agent host skeleton (workers in Phase 4).
- [x] Tests: **92 passing** (unit, architecture, authorization convention, integration on LocalDB).

### Phase 1 acceptance criteria
| Criterion | Result |
|-----------|--------|
| The app starts | ✅ Checked on screen (login → shell). |
| Manager and cashiers log in; wrong password → lockout after N attempts | ✅ Integration test + checked on screen. |
| A cashier calling a manager service directly is rejected | ✅ Integration test + convention test over every service method. |
| A Floor 2 station refuses Floor 1 use cases | ✅ Station policy unit tests. Real POS use cases arrive in Phase 3. |
| Stopping SQL shows the banner within 5 s and it recovers | ⚠ Detection and recovery verified in the log; the banner itself was not seen on screen (KI-011). |
| A schema mismatch blocks startup | ✅ Unit tests for missing, older and newer schemas and minimum app version. |

### Fixed during the Phase 1 check
- Password fields never reached the view model (binding default value). Fixed and checked on screen.
- Dates in right-to-left tables showed in the wrong order. Fixed with a left-to-right column style.
- Closing the window did not close the login session (WPF does not await `async OnExit`). Fixed; the session now records "app exit".

## Phase 2 checklist (2026-12-05)
- [x] Domain: categories (colour, channels, tax-exempt flag), products with variants (price lives on the variant, exactly one default), option groups and options, preparation methods with a fixed fee per order (D-02), the `SalesChannels` flags.
- [x] Price history: `ProductPriceHistory` and `PreparationMethodPriceHistory` are append-only (DENY UPDATE/DELETE); catalog tables are no-delete (deactivate instead). Every price change also writes a `Price.Changed` audit row.
- [x] Daily fish price screen (FR-CAT-06): every raw-fish item in one grid, Arabic digits accepted, changed rows highlighted, Save all in one transaction with optimistic concurrency (a stale sheet gets GEN-001).
- [x] Catalog screen: categories, product list with Arabic search and an inactive filter, product editor (details, variants, option groups, tax mode, channels, image, price history of the selected variant).
- [x] Options screen: option groups with their choices; preparation methods with fee history.
- [x] Product images stored in `BinaryAssets` (PNG/JPEG checked by content, ≤ 2 MB).
- [x] Arabic search normalisation (`ArabicText`): hamza forms, ة/ه, ى/ي, tashkeel, tatweel, Arabic-Indic digits. Duplicate product names are checked on the normalised name.
- [x] Menu seed (FR-CAT-10) transcribed from `menu/`: 10 categories, 118 products (27 raw fish), 2 option groups, 6 preparation methods. Setup imports it once, only into an empty catalog.
- [x] Sellable-menu query for the POS (`MenuQueryService`): hides inactive categories, products and variants and anything not offered on the station's channel. Floor 2 cannot read the raw-fish menu.
- [x] Migration `Catalog`; schema version 2, minimum app version 0.2.0.
- [x] Tests: **159 passing** (67 new).

### Phase 2 acceptance criteria
| Criterion | Result |
|-----------|--------|
| Create, edit and deactivate categories and products | ✅ Integration test + checked on screen. |
| A price change writes history and an audit row | ✅ Integration tests (product editor, daily sheet, preparation fee) + checked in the dev DB after editing on screen. |
| Deactivated items disappear from the POS but stay in history | ✅ Integration and unit tests on the sellable-menu query; history rows are kept (append-only). The POS screen itself arrives in Phase 3. |
| The seed imports the full menu | ✅ 118 products imported into the dev DB; unit test on the seed file; integration test that it imports once. Items to confirm are listed in KI-013. |

### Fixed during the Phase 2 check
- Clicking a price box only placed the caret, so typing mixed with the old price. Price boxes now select all on focus.
- The product list was squeezed at 1366×768. Columns rebalanced.
- Price history showed `85,50` (Egyptian decimal comma). It now shows `85.50` like the rest of the app.
- The mouse wheel stopped over the small grids in the editors. It now scrolls the form.

## Next up: Phase 3 (after owner review of Phase 2)
Core POS and orders: the sales screen per floor, cart, weight entry for raw fish, preparation choices, order numbering, dine-in tables, holding and resuming orders. Selling an item priced at 0 must be blocked (KI-014).
