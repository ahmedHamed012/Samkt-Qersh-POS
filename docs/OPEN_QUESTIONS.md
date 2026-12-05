# Open Questions and Assumptions to Confirm

Already answered (2026-12-04): **D-01** Arabic RTL · **D-02** fixed cooking fee per order per method · **D-03** floors are separate · **D-04** kitchen printer is USB on the Floor 2 PC · **D-05** whether VAT applies isn't known yet, so the manager can configure it; off by default (FR-SET-03).

Answers can arrive during Phase 1. Each question names the phase that needs it. When a question has a default assumption, it appears in *italics*; work proceeds on that assumption if no answer comes.

## A. Money and orders (needed before Phase 3–4) — highest priority

| ID | Question | Default assumption |
|----|----------|--------------------|
| Q-A1 | **Tax and legal requirements.** *VAT is partly answered (D-05): the manager can configure it.* Still open: Do you charge a **service charge** (e.g. 12 %) on indoor orders? Is the restaurant registered in, or required to join, the **Egyptian Tax Authority e-Receipt (الإيصال الإلكتروني)** system? (If so, that needs internet and an ETA integration, which is a significant addition.) Ask your accountant about these, and also whether raw fish is VAT-exempt. | *VAT is off until the manager turns it on, and prices include tax. No service charge and no e-receipt in v1.* |
| Q-A2 | Floor 1 takeaway: is the food **sent to the kitchen before payment**, or must the customer pay first? | *Sent first, paid before handover (A-04). Configurable.* |
| Q-A3 | Cooking fee (D-02): if one order has 2 kinds of fish both grilled, is it **one fee**? And 2 fish with different methods (grilled + fried) → **two fees**? Is the fee ever per fish piece instead? | *One fee per distinct cooking method per order (A-02).* |
| Q-A4 | If a customer buys raw fish **and** a takeaway meal: **one receipt or two**? | *Two separate orders and receipts (A-03).* |
| Q-A5 | Discounts: may cashiers give any discount without the manager? Up to what %? | *No. Every discount needs manager approval (limit 0 %, configurable).* |
| Q-A6 | Cash rounding: do you round totals (e.g. to the nearest 0.50 or 1 EGP) for cash? | *No rounding; exact to 0.01.* |
| Q-A7 | InstaPay: one InstaPay account or phone for the restaurant, or each cashier's own? Do you want to print an InstaPay handle or QR on the bill? | *One restaurant account. The handle/phone is printed on the pre-bill if configured.* |

## B. Operations (needed by the phase shown)

| ID | Phase | Question | Default assumption |
|----|-------|----------|--------------------|
| Q-B1 | 5 | Will the kitchen ever have a **screen**, or only the printer? Does anybody need to mark dishes "Ready"? | *Printer only. Statuses are optional and auto-complete on payment (A-09).* |
| Q-B2 | 3 | Is raw fish **weighed on a digital scale**? Brand/model, and can it connect to the PC (USB/serial)? | *Typed weight entry; scale integration later (A-10).* |
| Q-B3 | 7 | Delivery: Who pays the delivery fee (customer)? Does the **driver keep the fee**, get a commission, or a fixed amount per order? Does the driver collect cash from the customer and settle at the end of the day? | *The customer pays a configurable fee. Driver commission rule is configurable (default: the driver keeps nothing; settled daily). COD is supported.* |
| Q-B4 | 3 | Business hours: does the restaurant work after midnight? When does a "day" end? | *Business day cutoff at 05:00 (A-13).* |
| Q-B5 | 4 | **Printer models** for the 3 printers (brand, 58 or 80 mm, auto-cutter?). | *80 mm ESC/POS-compatible with cutter. Validated in the Phase 4 test.* |
| Q-B6 | 4 | Is there a **cash drawer** connected to a receipt printer on Floor 1 and/or Floor 2? | *Yes on both (kick on cash payment). Configurable.* |
| Q-B7 | 3 | How many tables on Floor 2, and do they have names or zones (e.g. family section)? | *Configured by the manager after install.* |
| Q-B8 | 8–9 | Payroll: Are **salary advances (سلف)** common? Overtime paid? Late penalties? Weekly day off per employee? Can unused leave carry over to the next month? | *Advances supported as deductions; no overtime; no late penalty (only missing-hours deduction if enabled); fixed weekly schedule per employee; no carry-over.* |
| Q-B9 | 6 | Inventory: are fish bought by weight from a supplier and sold by weight 1:1 (cleaning waste not tracked)? Do the meals (وجبة بلطي...) take fish from the same stock as raw sales? | *Yes to both; meal recipes use an average fish weight.* |
| Q-B10 | 3 | Does the same cashier sometimes work on both floors, or does a manager also act as cashier? | *Any cashier account can log in on the station it is allowed on (configurable per user); managers can sell on any station.* |

## C. Environment and assets

| ID | Question | Why |
|----|----------|-----|
| Q-C1 | Please send the **original logo file** (high resolution / vector) and, if available, a black-and-white version. | The menu photo is not good enough for the app or the receipts. |
| Q-C2 | PC specs (Windows version, RAM, disk) for both PCs; router model; can we set a **fixed IP / DHCP reservation**? Are the PCs connected by cable or Wi-Fi? | Installer and network reliability. |
| Q-C3 | Is there internet at the restaurant? Where should off-site backups go (USB drive taken home, Google Drive/OneDrive folder)? | Backup strategy, SQL Express download. |
| Q-C4 | Is the business's annual revenue below USD 1M? (QuestPDF free community license for PDF exports.) | Licensing — otherwise we use a different PDF library. |
| Q-C5 | Do you want a **code-signing certificate** (~USD 200–400/year)? Without one, Windows SmartScreen shows a warning when the installer runs. | Installer trust. |
| Q-C6 | Final product name shown in the app and installer — «سمكة قرش» or a separate product name? | Branding/installer. |
