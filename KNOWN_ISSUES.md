# Known Issues and Risks

This file tracks risks identified in Phase 0 and defects found since.

| ID | Type | Severity | Description | Mitigation / owner |
|----|------|----------|-------------|--------------------|
| KI-001 | Risk | High | The Floor 2 PC is off or its agent is stopped → kitchen tickets from Floor 1 can't print (kitchen printer is USB on PC2, D-04). | Heartbeat banner on all stations; manager redirect to the Floor 1 printer; recommend keeping PC2 on during opening hours. Consider a network kitchen printer in the future. |
| KI-002 | Risk | High | A network or PC1 outage stops all financial operations (no offline mode, by design, ADR-014). | Wired LAN, UPS on PC1 and the router, fixed IP; local draft carts; clear diagnostics. |
| KI-003 | Risk | Medium | Some cheap USB thermal printers don't report paper-out or offline through the Windows spooler, so a "printed" status may be false. | Test the owner's models in Phase 4 (Q-B5); a reprint is always available; kitchen age alerts. |
| KI-004 | Risk | Medium | 2-tier design: SQL credentials on the stations could be misused by someone with admin access to a PC. | DPAPI, non-admin Windows accounts for cashiers, DB DENY rules, audit (ADR-005). |
| KI-005 | Open | High | It is unknown whether the ETA e-receipt is required (Q-A1). If it is, that is a significant scope addition (needs internet + an ETA integration). VAT itself is covered: the manager can configure it (D-05). | Owner or accountant to confirm before Phase 4. |
| KI-006 | Env | — | ~~The dev PC has only the .NET 9 SDK.~~ **Resolved 2026-12-05:** .NET 10 SDK 10.0.404 installed. | — |
| KI-007 | Asset | Medium | Only a photo of the logo is available. | Owner to supply vector/high-res + monochrome versions (Q-C1). |
| KI-008 | Licensing | Low | QuestPDF community license requires revenue < USD 1M. | Confirm (Q-C4), or use an MIT PDF library. |
| KI-009 | Asset | Low | The Cairo and Lalezar font files are not in the repo yet. The UI falls back to Segoe UI, which renders Arabic correctly. | Add the OFL font files under `Desktop/Assets/Fonts` and reference them as embedded resources (they are also needed by the receipt renderer in Phase 4). |
| KI-010 | Test gap | Medium | The production path (SQL Server Express named instance, mixed-mode authentication, `fishpos_app` login) has not been run on this PC. Development and tests used LocalDB with Windows authentication. The DENY rules were verified by impersonating a member of `app_rw`. | Run Setup in "SQL login" mode against SQL Server Express before Phase 4's two-PC smoke test (R-4). |
| KI-011 | Test gap | Low | The offline banner was not seen on screen. LocalDB restarts itself on the next connection attempt, so the outage lasted about 2 s. The monitor logged "connection lost" and "restored" correctly. | Re-test by stopping the SQL Server Express service (needs administrator rights) during the R-4 smoke test. |
| KI-012 | Limitation | Low | Setup in Phase 1 configures only the primary PC. A second PC cannot be paired yet. | Pairing code + secondary mode come with the installer work (Phase 11). For earlier two-PC testing, copy the connection settings manually or run Setup on PC2 against PC1's server name. |
| KI-013 | Data | Medium | The menu photos do not show a price for 15 items: تونة، أخطبوط مشوي، أخطبوط سلطة، سطل ميكس سي فود، كفتة جمبري، سلطة رنجة، شاورما رنجة، سلطة بطارخ رنجة، بسبوسة بطارخ، طاجن فسفور، طاجن فسفور عالي، طاجن سمكة قرش، شوربة استاكوزا، سندوتش بطارخ، سندوتش كفتة جمبري. They are imported **inactive** at price 0. The name "بطاطس مخللة" is uncertain in the photo. | Owner to give the prices (and confirm the name), then activate the items on the Catalog screen. |
| KI-014 | Data | Medium | Raw fish is imported at price 0 because it is priced daily, and the preparation fees are 0 until the owner sets them (D-02). | Manager enters today's prices on the daily price screen before opening. Phase 3: the POS must refuse to sell an item whose price is 0. |
