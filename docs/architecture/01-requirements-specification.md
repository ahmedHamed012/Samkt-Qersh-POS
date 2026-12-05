# 01 — Requirements Specification

**Product:** Fish Restaurant POS & Management System (working name)
**Customer:** سمكة قرش — أسماك طازة للمأكولات البحرية (Shark Fish — fresh fish & seafood)
**Phase:** 0 (analysis). Status: **Draft, waiting for owner review**
**Date:** 2026-12-04

This document turns the owner's brief into numbered requirements. The other documents refer to these IDs:

- `FR`: functional requirement.
- `BR`: business rule.
- `NFR`: non-functional requirement.
- `A`: assumption.
- `D`: decision confirmed by the owner.
- `EC`: edge case.

Open questions are kept in [../OPEN_QUESTIONS.md](../OPEN_QUESTIONS.md).

---

## 1. Confirmed decisions (from the owner, 2026-12-04)

| ID | Decision | Impact |
|----|----------|--------|
| D-01 | **The UI and receipts are Arabic, right-to-left.** English can be added later. Every user-facing string goes into resource files from day one. | WPF `FlowDirection=RightToLeft` and Arabic fonts. Receipts are rendered as images, because thermal printers usually cannot shape Arabic text (see printing strategy). |
| D-02 | **Raw-fish cooking (التسوية) is a fixed fee per order, set for each cooking method.** | A `CookingMethod` master table holds a fee. A raw-fish order that requests cooking gets a `Cooking` charge line plus a kitchen preparation ticket. |
| D-03 | **The two floors are separate.** Indoor customers order only from the Floor 2 menu. Raw fish on Floor 1 is takeaway only. | There is no cross-floor order transfer. Each order belongs to exactly one station and one channel. |
| D-04 | **The kitchen printer is USB-connected to the Floor 2 PC.** | Jobs go into a print queue in the database. The *Station Agent* Windows service on the Floor 2 PC prints them, so Floor 1 never talks to the printer directly. |
| D-05 | **VAT is configurable by the manager.** On 2026-12-04 the owner said it is not yet known whether VAT applies. It is off by default. | A tax settings screen (FR-SET-03), a tax snapshot on each order, and tax lines on receipts and in reports. Turning VAT on later needs no code or schema change. |

## 2. What the menu tells us

The two menu photos in `menu/` show:

- **Raw fish is sold "at today's price"** (الأسماك حسب سعر اليوم). The list includes بلطي، بوري، لوت، دنيس، قاروص، مكرونة بلدي، بربون، مرجان، سبيط، كاليماري، كابوريا (male and female), بلح البحر، جندوفلي، شعور، ناجل، وقار، ثعبان، بياض، سالمون، تونة، ماكريل، جمبري، استاكوزا، بكلاويز، and بطارخ. Prices change daily, so price updates must be fast (FR-CAT-06).
- **Every cooking style is available, and marinated fish is sold** (جميع أنواع التسوية متوفرة — يوجد سمك متبل). Some raw-fish sales need cooking or marinating, which confirms the preparation-ticket flow.
- **The cooked menu has 11 sections:** الوجبات (meals), الشوربة (soups), الطواجن (tagines), الأطباق (dishes), السلطات (salads), الصوصات (sauces), الأرز (rice), المكرونة (pasta), السندوتشات (sandwiches), and others.
- **Some items have variants with their own prices.** For example, sandwiches come in بلدي / فرنساوي bread at different prices (60/70), and shrimp comes in medium and large sizes. → Product **variants** (FR-CAT-04).
- **Some items have options with no price change.** For example, pasta in red or white sauce, penne or spaghetti, and "rice of your choice" (أرز حسب الطلب). → Product **options** (FR-CAT-05).
- **Some dishes are sold by weight** (بسبوسة بطارخ حسب الوزن), and a few have no printed price (market price). → Any product may be sold by weight, and the cashier may enter a price only for products flagged "open price".
- **Restaurant details:** the address (143 شارع الأربعين، متفرع من جسر السويس خلف حديقة بدر), two phone/WhatsApp numbers, the tagline «البحر في طبقك... والطعم في قلبك», and the note "there is a dining hall". All of these are configurable settings. None are hardcoded.

## 3. Actors and stations

| Actor | Where | Can do |
|-------|-------|--------|
| Manager | Mainly PC1 (Floor 1). May log in on any station. | Everything (section 4.1 of the brief). |
| Floor 1 cashier | PC1 | Raw-fish sales, takeaway orders, delivery orders (A-10), and their own cash session. |
| Floor 2 cashier | PC2 | Indoor table orders and their own cash session. |
| Employee (any, including staff without a login) | Any station, through the attendance screen | Start and end their attendance shift with an employee code + PIN. |
| Delivery driver | No login | Data subject only. The manager or cashier records their assignments and settlements. |
| Station Agent (Windows service) | PC1 and PC2 | Prints queued jobs, reports a heartbeat, and runs scheduled backups (PC1 only). |

## 4. Functional requirements

### 4.1 Identity, access and stations (IAM)
- **FR-IAM-01** Users log in with a username and password. Passwords are hashed with PBKDF2 (ASP.NET Core Identity `PasswordHasher` v3 format).
- **FR-IAM-02** Roles (*Manager*, *Cashier*) map to fine-grained permissions such as `Orders.Discount.Apply` and `Inventory.Adjust`. Permissions are code constants that get seeded into the DB.
- **FR-IAM-03** Every use case checks permissions in the **Application layer**. Hiding UI elements is only a convenience.
- **FR-IAM-04** Each install is bound to a workstation record (`Floor1` or `Floor2`). A cashier only gets the POS for their station type. The application layer rejects any attempt to create an order for a channel the station does not serve (for example, DineIn on Floor 1).
- **FR-IAM-05** Manager override: when a cashier action needs a higher permission (such as a discount above their limit, a void, or a refund), a manager can approve it on the spot by entering their credentials or PIN. The approving manager is recorded.
- **FR-IAM-06** Logging out ends only the **login session**. It never ends an attendance shift or a cash session (BR-SHIFT-01).
- **FR-IAM-07** The system locks the screen after a configurable idle time. Locking does not log out or end anything.

### 4.2 Catalog: categories, products and prices (CAT)
- **FR-CAT-01** Categories have a name, display order, colour or icon, an active flag, and a **sales channel visibility** (RawFish, Takeaway, DineIn, Delivery).
- **FR-CAT-02** Products have:
  - an Arabic name (plus an optional English name), a category, and a unit (KG, piece, plate, ...);
  - a `SoldByWeight` flag and the current price;
  - flags for `TrackInventory`, `RequiresKitchen` and `AllowOpenPrice`;
  - an active flag and a display order.
- **FR-CAT-03** Products are visible per channel. For example, raw fish appears only on Floor 1's Raw Fish tab.
- **FR-CAT-04** **Variants** (for example بلدي / فرنساوي, or medium / large) each have their own price and price history.
- **FR-CAT-05** **Option groups** (for example sauce, pasta type, or rice choice) can be required or optional, single or multi-select, and each option can add an optional price delta.
- **FR-CAT-06** Fast daily price update screen: one grid for all raw-fish items, with inline price editing and a single "Save all" that writes one price-history row per change.
- **FR-CAT-07** Every price change is recorded in `ProductPriceHistory` with the old price, new price, user and time. The change is also audit-logged.
- **FR-CAT-08** Cooking methods for raw fish (`CookingMethod`: مشوي، مقلي، صيادية، سنجاري، ...) each have a **fixed fee per order** (D-02). Preparation-only options (تنظيف، تتبيل) have an optional fee and a "requires kitchen" flag.
- **FR-CAT-09** Recipes (bill of materials) for products and variants. See INV.
- **FR-CAT-10** Initial catalog seed: the Phase 2 transcription of the menu photos into a seed file. The owner checks it before go-live.

### 4.3 Floor 1 POS: raw fish (RF)
- **FR-RF-01** Products appear as large cards grouped by category. Each card shows the name, price per KG, stock (if the user has the `Inventory.ViewStock` permission), and the category.
- **FR-RF-02** Picking a product opens a weight keypad with 3 decimals (grams). The line total is calculated and shown live: `round(weight × price, 2)`.
- **FR-RF-03** Each line can carry a **preparation request**: none, cleaning, marination, or cooking (method). Any request flagged "requires kitchen" produces a kitchen preparation ticket (`RAW FISH PREPARATION – Order #…`).
- **FR-RF-04** When cooking is requested, the order gets one **cooking charge per cooking method used** at the method's fixed fee (D-02, A-02).
- **FR-RF-05** The customer name and phone are optional. They are required when preparation is requested, so the kitchen and cashier can call the customer when it is ready.
- **FR-RF-06** Payment and receipt follow PAY and RCPT.
- **FR-RF-07 (optional, Q-B2)** A digital scale may later be connected over serial or USB HID. The weight field accepts typed entry now and keeps an `IWeightSource` seam for later.

### 4.4 Floor 1 POS: takeaway and delivery (TA)
- **FR-TA-01** The Takeaway tab is visually separate from Raw Fish (different tab and accent colour). It shows food categories and products.
- **FR-TA-02** Quantities, variants, options and item notes per line.
- **FR-TA-03** Order-level discount (within the cashier's limit, otherwise manager override) and extra charges.
- **FR-TA-04** "Send to kitchen" creates the order, a kitchen ticket and a kitchen print job in **one transaction**.
- **FR-TA-05** A takeaway order can be marked as **Delivery**. This captures the address, adds a delivery fee, and lets the cashier or manager assign a driver (DLV).

### 4.5 Floor 2 POS: dining tables (DI)
- **FR-DI-01** A visual floor layout. Tables are cards placed on a grid (position set by the manager) and grouped into zones.
- **FR-DI-02** Each card shows the table number, status (colour + icon + text), active order total, customer name, and time since the order opened.
- **FR-DI-03** Table status is **derived from the table's open order**, never stored on its own. That way it cannot get out of sync:
  - *Available* = no open order.
  - *Occupied* = an open order with no items sent yet.
  - *Active order* = items have been sent to the kitchen.
  - *Waiting for payment* = the bill has been printed or requested, or an InstaPay payment is pending.
- **FR-DI-04** Open a table → enter the customer's name and phone (optional) → add items → send to kitchen (round 1) → add more items → send (an "additional items" ticket for round N) → print the bill → pay → the order closes and the table becomes available.
- **FR-DI-05** Removing items: an unsent item can be deleted freely. A sent item can only be voided with the `Orders.VoidSentItem` permission (or a manager override) and a reason. The void prints a **VOID** kitchen ticket.
- **FR-DI-06** Move an order to another free table, and merge tables (A-06). **Split bill is out of scope for v1** (A-06), although split *payment* is supported (FR-PAY-05).
- **FR-DI-07** The table screen refreshes on its own (polling every ≤3 s) so it reflects changes made by others, for example a manager cancelling an order.

### 4.6 Orders: common rules (ORD)
- **FR-ORD-01** Order types: `RawFish`, `Takeaway`, `Delivery`, `DineIn`. Each is tied to one workstation and one creating cashier.
- **FR-ORD-02** Numbering:
  - a unique, ever-increasing `OrderNo` for reference;
  - a daily `DisplayNo` that resets each **business day**, for kitchen and receipt display (`#1025`);
  - a `ReceiptNo` assigned at payment.
- **FR-ORD-03** Order lines snapshot the product name, variant, options, unit, unit price, and quantity or weight. A later price change never alters a saved line (BR-FIN-02).
- **FR-ORD-04** Discounts can be a percentage or an amount, at order level (line-level is optional). Each discount records its reason, the user who applied it, and who authorized it.
- **FR-ORD-05** Charges have a type: `Cooking`, `Delivery`, `Service`, or `Other`. They can be a fixed amount or a percentage.
- **FR-ORD-06** Totals are calculated by one pure domain service, `OrderTotalsCalculator`, which is fully unit-tested (BR-FIN-03).
- **FR-ORD-07** Order cancellation:
  - before anything is sent or paid: allowed for the cashier who created it;
  - after items are sent: needs `Orders.Cancel` and a reason;
  - after payment: not a cancellation but a **refund** (FR-PAY-07).
- **FR-ORD-08** Every order status change is written to `OrderStatusHistory`.
- **FR-ORD-09** Duplicate submissions are prevented. Each submit or pay command carries a client-generated `IdempotencyKey`, and a unique index rejects replays (NFR-REL-03).

### 4.7 Payments (PAY)
- **FR-PAY-01** Payment methods are `Cash` and `InstaPay`. Both are stored as data, so another method could be added later.
- **FR-PAY-02** Cash: enter the amount received; the system shows the change and records `Tendered` and `Change`. The order closes when it is fully paid.
- **FR-PAY-03** InstaPay is a two-step payment:
  1. It is created as **Pending** (the order becomes *Waiting for payment*).
  2. The cashier explicitly presses **Confirm received**. The system records the confirming user and time, plus an optional reference (sender name, phone or transaction ref).
  3. Only then is the payment **Paid**. There is never an automatic confirmation.
- **FR-PAY-04** Payment statuses: `Pending`, `Paid`, `Cancelled`, `Refunded`. A pending InstaPay payment can be cancelled (money not received), which returns the order to *unpaid*.
- **FR-PAY-05** **Split payment** (cash + InstaPay on the same order) is supported. The order is *Paid* when the sum of its *Paid* payments equals the total.
- **FR-PAY-06** Every payment is linked to the **cash session** (cashier shift) that took it.
- **FR-PAY-07** Refunds:
  - need the `Payments.Refund` permission and a reason;
  - can be full or partial;
  - are recorded as **new** refund transactions, and the original payment rows are never edited;
  - a cash refund reduces the current cash session's expected cash;
  - stock is returned only if the manager chooses "return to stock" (A-08).
- **FR-PAY-08** Pending InstaPay payments appear in a "Pending confirmations" panel on both POS screens and on the dashboard.

### 4.8 Receipts (RCPT)
- **FR-RCPT-01** The cashier receipt contains:
  - the logo, restaurant name, address and phones;
  - the receipt number, order number, and order type;
  - the table, customer name and customer phone, when present;
  - the cashier, and the date and time;
  - the lines (name, qty/weight, unit price, line total);
  - discounts, charges, subtotal and total;
  - when tax is enabled: the tax name, rate and amount (for example «شامل ضريبة القيمة المضافة 14 %: 12.28» when prices include tax), and the tax registration number;
  - the payment method(s) and status (for example «InstaPay – تم التأكيد»);
  - the footer.
- **FR-RCPT-02** A **pre-bill** (bill before payment) is supported for dine-in. It is clearly marked «فاتورة مبدئية – غير مدفوعة» (provisional — unpaid).
- **FR-RCPT-03** Reprints carry a «نسخة» (COPY) banner with the reprint count. Each reprint is logged.
- **FR-RCPT-04** Supports 58 mm and 80 mm paper, chosen per printer.

### 4.9 Kitchen (KIT)
- **FR-KIT-01** Kitchen routing:
  - DineIn and Takeaway/Delivery items flagged `RequiresKitchen` → kitchen ticket;
  - raw-fish lines with a kitchen-flagged preparation → kitchen ticket;
  - raw fish with no preparation → no ticket.
- **FR-KIT-02** Kitchen ticket types: `New`, `Additional` (round N of an existing order), and `Void`. A header line identifies the source: `داخلي – طاولة 4` / `تيك أواي – #1025` / `تجهيز سمك – #1026` / `دليفري – #1030`.
- **FR-KIT-03** A ticket contains:
  - the order number, source, table, and round number;
  - the lines (name, variant, options, qty or weight, preparation/cooking method, notes);
  - the creation time and cashier.
- **FR-KIT-04** Preparation status per ticket: `Pending → Preparing → Ready → Completed`, plus `Cancelled`. Every change goes to the status history.
- **FR-KIT-05** The kitchen monitoring screen (manager, or any authorized station) lists open tickets with their age, status and print status, and can change the status.
- **FR-KIT-06** Printing is a separate concept from ticket status (see PRN). A ticket can be *Pending* with print status *Failed*. Failed or missing prints are visible and can be reprinted.

### 4.10 Printing (PRN)
- **FR-PRN-01** All printing goes through a **durable print queue** (`PrintJobs`) in the database.
- **FR-PRN-02** Each printer configuration has:
  - a logical role (`Floor1Receipt`, `Floor2Receipt`, `Kitchen`);
  - a host workstation and a Windows printer name, picked from the installed printers;
  - paper width and printer mode (ESC/POS raster or Windows driver);
  - cut and drawer-kick options, and copies.
- **FR-PRN-03** The Station Agent on each PC prints the jobs whose printer is hosted on that PC. It records every attempt (`PrintJobAttempts`) and retries with backoff. After N failures the job is marked `Failed` and shown to the users.
- **FR-PRN-04** A job counts as printed only after the spooler accepts it without an error. A spooler error, offline printer, or timeout → `Failed`. There is no silent success.
- **FR-PRN-05** Test print from settings and from the installer. A Kitchen printer test sent from PC1 shows whether the PC2 agent is reachable.
- **FR-PRN-06** Agent heartbeat. If the kitchen printer's host agent has been silent for more than 30 s, every POS shows a red banner: «طابعة المطبخ غير متصلة» (kitchen printer offline).
- **FR-PRN-07** Fallback: the manager can temporarily redirect a printer role to another printer, for example the kitchen to the Floor 2 receipt printer.

### 4.11 Inventory (INV)
- **FR-INV-01** Inventory items are separate from products. Each has:
  - a name, category, and base unit (KG, piece, litre, ...);
  - the current quantity, `decimal(18,3)`, and a minimum threshold;
  - an average cost, an optional current selling price reference, and an active flag.
- **FR-INV-02** Recipes (BOM): a product or variant consumes N inventory items × quantity per sold unit. **Raw-fish products use a 1-line recipe** (1.000 KG of the fish item per 1 KG sold), so all deductions follow one mechanism.
- **FR-INV-03** Stock receipts carry a supplier (optional), date, lines (item, qty, unit cost), notes and the receiving user. Confirming a receipt increases stock and updates the moving average cost.
- **FR-INV-04** Automatic deduction happens when stock is **committed**:
  - raw fish: when the order is submitted;
  - kitchen items: when the item is sent to the kitchen.

  Deduction quantity = sold qty × recipe qty.
- **FR-INV-05** Every quantity change writes an `InventoryMovement` with:
  - the previous qty, delta and new qty;
  - the type (`Receipt`, `Sale`, `SaleReversal`, `Waste`, `Adjustment`, `CountCorrection`);
  - the related order line, receipt or count;
  - the user, time, unit cost snapshot, and reason.

  Quantities are never changed without a movement.
- **FR-INV-06** Manual adjustments and **waste/spoilage** need a reason and permission. Both are audited.
- **FR-INV-07** Stock count (reconciliation): enter counted quantities and review the variance. Confirming creates `CountCorrection` movements.
- **FR-INV-08** The dashboard shows:
  - current quantities, low-stock and out-of-stock items;
  - movement history with filters;
  - received, sold and wasted quantities per period;
  - the estimated value (qty × average cost).
- **FR-INV-09** Negative stock **is allowed but flagged**, by default (A-07). Configurable: *Allow* or *Block*.

### 4.12 Delivery (DLV)
- **FR-DLV-01** Drivers have a name, phone, national ID (optional), vehicle notes, and an active flag.
- **FR-DLV-02** A delivery order has a customer (name, phone, address), a delivery fee (an order charge), an assigned driver, and timestamps for `Assigned`, `OutForDelivery`, `Delivered`, `Cancelled` and `Returned`.
- **FR-DLV-03** Cash on delivery: the payment is recorded with `CollectedBy = Driver` and goes into the **driver's custody**, not the cashier's drawer.
- **FR-DLV-04** Driver settlements:
  - daily (or ad-hoc) per driver;
  - expected cash = COD collected − driver commission (if paid from the collected cash, Q-B3);
  - the amount handed over is entered, and the difference is recorded.

  Settlements are separate from cash sessions.
- **FR-DLV-05** Commission rules can be configured per driver or globally: none, a fixed amount per delivered order, or a percentage of the delivery fee. The delivery fee and the commission are separate fields.
- **FR-DLV-06** Daily and monthly driver summaries: orders assigned, delivered and cancelled, order totals, collected, settled and outstanding.

### 4.13 Employees and attendance (ATT)
- **FR-ATT-01** Employee profile (see brief section 14), plus an employee code and attendance PIN (hashed). An employee may or may not have a user login.
- **FR-ATT-02** Attendance screen (reachable from the login screen without logging in): enter the employee code + PIN, then press **Start shift** or **End shift**.
- **FR-ATT-03** At most one open attendance record per employee (DB filtered unique index). A duplicate start shows the existing open record.
- **FR-ATT-04** Overnight shifts are supported. A shift belongs to the business date of its start.
- **FR-ATT-05** Forgotten end shift: after a configurable time (default 16 h), an open record is flagged `MissingClockOut`. **The system never invents an end time.** The manager corrects it with a reason.
- **FR-ATT-06** Manager corrections (add, edit or delete-as-void) keep the original values, the new values, a reason, and the user. They are audited.
- **FR-ATT-07** Leave records: date range, type (paid/annual, unpaid, sick), notes, and approver.
- **FR-ATT-08** Attendance reports cover: working days, hours, average hours, late arrivals (when the schedule has a start time), missing hours, leave days, and history.

### 4.14 Cash sessions: cashier operational shift (CSH)
- **FR-CSH-01** A cash session belongs to **one workstation's cash drawer** and one cashier. It holds the opening float, opened and closed times, and its status.
- **FR-CSH-02** At most one open cash session per workstation (DB filtered unique index).
- **FR-CSH-03** The cashier must have an open cash session to take payments. Orders can be created without one; the cashier is prompted at payment time.
- **FR-CSH-04** Cash movements inside a session: pay-in, pay-out or petty expense (reason required), and cash refunds.
- **FR-CSH-05** Closing a session:
  1. The cashier counts the cash (a denomination helper is optional).
  2. The system shows the expected cash (`opening float + cash payments − cash refunds ± cash movements`), the actual count, and the difference.
  3. The system prints a Z-style session report.

  Closing does **not** log out the user.
- **FR-CSH-06** Cashier handover in the middle of the day = close one session and open a new one. Open dine-in orders stay open. Each payment belongs to the session that took it.

### 4.15 Payroll (PAYR)
- **FR-PAYR-01** Pay settings per employee: monthly salary, expected hours per day, weekly working days (schedule), monthly leave allowance, salary period start day, and payroll policy.
- **FR-PAYR-02** Payroll policy (configurable, named, assignable). The rule switches are:
  - deduct missing hours (yes/no, with a basis);
  - deduct unpaid absence days (yes/no);
  - late grace minutes;
  - whether absences consume the leave allowance first;
  - overtime (off by default);
  - rounding.
- **FR-PAYR-03** Period computation: the period runs from the start day to the day before the next start day. If the start day is greater than the number of days in the month, it is clamped to the month's last day.
- **FR-PAYR-04** The payroll calculation engine is pure and unit-tested. It outputs **line items** (base, absence deduction, missing-hours deduction, bonus, other deduction, advance repayment, ...), each with its quantity, rate, amount and formula text, plus the net salary.
- **FR-PAYR-05** Payroll run lifecycle: `Draft` (can be recalculated) → `Approved` (snapshot frozen) → `Paid`. Approved records are immutable. Corrections are explicit **payroll adjustments** that reference the original, applied in a later period or as an adjustment run.
- **FR-PAYR-06** The breakdown screen shows every input the run used (the attendance and leave snapshot) and every line of the calculation.

### 4.16 Reports (RPT)
- **FR-RPT-01** Every report has the date filters Today, Yesterday, This week, This month, and Custom. They use **business dates** (BR-TIME-02).
- **FR-RPT-02** Sales; Sales by order type; Sales by cashier; Payments; Product performance (weight products aggregated in KG); Inventory; Delivery drivers; Attendance; Payroll; Financial summary.
- **FR-RPT-03** The financial summary separates:
  - **sales** (gross, discounts, charges, net sales);
  - **collections** (cash, confirmed InstaPay, refunds);
  - **expenses** (petty cash, receipts cost).

  It never labels anything "profit", except the separate *estimated gross margin* report, which needs costs.
- **FR-RPT-04** A pending InstaPay payment is never counted as collected (BR-FIN-05).
- **FR-RPT-05** Export to Excel (.xlsx), PDF (Arabic RTL), and CSV (UTF-8 with BOM, so Excel shows Arabic correctly).
- **FR-RPT-06** From any dashboard tile, the manager can open the underlying records.

### 4.17 Manager dashboard (DASH)
- **FR-DASH-01** The tiles listed in brief section 17, refreshed every 15 s, cover both floors. The Floor 2 activity is visible from PC1.

### 4.18 Settings (SET)
- **FR-SET-01** All business configuration listed in brief section 20 is stored in the database (`ApplicationSettings`, a typed key/value with validation). Workstation-local settings (connection, workstation id) live in `%ProgramData%\FishRestaurant\station.json`, with the secrets encrypted by DPAPI.
- **FR-SET-02** Every settings change is audited with the old and new value.
- **FR-SET-03** **Tax (VAT) settings** (D-05). Users with the `Settings.Tax.Manage` permission (Manager/Owner) manage them:
  - `Tax.Enabled` (default **off**).
  - `Tax.RatePercent` (default 14.00, range 0–100, `decimal(9,4)`).
  - `Tax.PricesIncludeTax` (default **on**). When on, menu prices already include tax: the customer pays the same price, and the tax is taken out of it. When off, tax is added on top.
  - `Tax.NameAr` (default «ضريبة القيمة المضافة») and `Tax.RegistrationNo` (رقم التسجيل الضريبي). The registration number is printed on receipts when it is set.
  - `Tax.ApplyToCharges` (default on): whether cooking, delivery and service charges are taxed.
  - A product, or a whole category, can be marked **tax-exempt**. Products inherit their category's setting. Fresh raw fish may be VAT-exempt in Egypt; the owner's accountant should confirm.
  - A change applies **only to orders created after it**. Open orders keep the tax snapshot taken when they were created, so totals never change while a cashier is working. The settings screen shows how many open orders still use the old values.
  - Changing the tax settings requires a confirmation and a reason, and is audited (FR-SET-02).

### 4.19 Backup and restore (BAK)
- **FR-BAK-01** Manual backup, plus scheduled backups run by the PC1 Station Agent. The default is daily at closing time plus every 4 h during opening hours (configurable).
- **FR-BAK-02** Backups use `BACKUP DATABASE … WITH CHECKSUM`, then `RESTORE VERIFYONLY`, then a copy to a secondary location (external drive or network share). A retention policy applies.
- **FR-BAK-03** Backup history (time, file, size, verified, copied, error). The dashboard shows the last successful backup and alerts when it is older than 26 h.
- **FR-BAK-04** Restore runs from the Maintenance tool on PC1. It requires that the Floor 2 app is closed (single-user mode), and it takes a safety backup of the current DB first.

### 4.20 Audit (AUD)
- **FR-AUD-01** Audit records hold: the user, workstation, action, entity type and id, old values (JSON), new values (JSON), reason, and UTC time. They are written **in the same transaction** as the change.
- **FR-AUD-02** Audited actions: everything in brief section 22, plus logins, failed logins, manager overrides, print reprints, backups and restores.
- **FR-AUD-03** The database account the application uses cannot UPDATE or DELETE audit rows (`DENY` permissions).

## 5. Business rules

### Financial
- **BR-FIN-01** All money uses `decimal(18,2)`, quantities and weights `decimal(18,3)`, and rates and percentages `decimal(9,4)`. No `float` or `double` anywhere in calculations.
- **BR-FIN-02** Saved order lines, payments and receipts are never recalculated from current master data.
- **BR-FIN-03** Order total calculation order:
  1. Line total = round(qty × unit price + options delta × qty, 2).
  2. Subtotal = Σ line totals (non-voided lines).
  3. Discounts apply to the subtotal (a percentage is rounded to 2 dp; an amount is capped at the subtotal).
  4. Percentage charges apply to (subtotal − discounts); fixed charges are added as they are.
  5. Tax applies only if it is enabled in the order's tax snapshot (FR-SET-03). Taxable base = taxable lines − their share of the order discount (pro rata) + taxable charges.
     - Prices exclude tax: tax = round(base × rate / 100, 2). It is added to the total.
     - Prices include tax: tax = round(base × rate / (100 + rate), 2). It is shown on the receipt but **not added**, because the prices already contain it.
  6. Total = subtotal − discounts + charges + tax. The tax is added only when prices exclude tax.
  7. The total is never negative.

  Rounding is `MidpointRounding.AwayFromZero` at 2 dp, applied at each step listed above.
- **BR-FIN-04** A paid order is immutable. It can only be changed through a refund or an audited correction document.
- **BR-FIN-05** Collected revenue = Σ payments in status `Paid` (by payment confirmation time), minus Σ refunds. Pending, cancelled and refunded statuses are reported separately.
- **BR-FIN-06** Financial records (orders, payments, refunds, cash sessions, settlements, payroll) are never hard-deleted. The DB role denies DELETE on them.
- **BR-FIN-07** Cashier cash and driver custody are separate ledgers that never mix (FR-DLV-03).

### Time
- **BR-TIME-01** Timestamps are stored in UTC (`datetime2(3)`) and shown in Africa/Cairo local time, including Egyptian DST.
- **BR-TIME-02** **Business date**: an order, payment, attendance record or cash session gets a business date using a configurable day cutoff (default 05:00). A sale at 01:30 belongs to the previous business day.

### Shifts
- **BR-SHIFT-01** Three independent concepts that are never mixed:
  - **login session** (authentication);
  - **attendance shift** (employee time, which drives payroll);
  - **cash session** (drawer money, which drives reconciliation).

### Concurrency
- **BR-CONC-01** At most one open order per table (DB filtered unique index on `Orders(TableId) WHERE IsOpen = 1`).
- **BR-CONC-02** Concurrent edits to the same order are detected with optimistic concurrency (`rowversion`). The second writer reloads the order and sees what changed.
- **BR-CONC-03** Stock is updated atomically in SQL (`UPDATE … SET Qty = Qty - @d OUTPUT deleted.Qty, inserted.Qty`) inside the order transaction. Code never reads, modifies and writes stock in separate steps.

## 6. Non-functional requirements

| ID | Requirement |
|----|-------------|
| NFR-PERF-01 | POS actions (add item, open table) respond in under 200 ms locally and under 500 ms over the LAN. Submitting an order takes under 1 s. A kitchen ticket prints within 3 s of being sent while the agent is healthy. |
| NFR-REL-01 | No independent offline database. When the DB cannot be reached, a red banner appears and financial commands are disabled. The unsent cart is kept in memory and in a local draft file, so it survives a crash and can be submitted after the connection returns. |
| NFR-REL-02 | Brief transient faults are retried automatically with EF Core's `SqlServerRetryingExecutionStrategy`. Retries are safe because commands are idempotent (NFR-REL-03). |
| NFR-REL-03 | Submit order, send to kitchen, pay, confirm InstaPay, refund and close session all carry an idempotency key with a unique DB constraint. |
| NFR-REL-04 | Every financial or inventory command runs in exactly one DB transaction. A print job is also written in that transaction (the outbox pattern), so a committed order always has its print job. |
| NFR-SEC-01 | Passwords and PINs are hashed. The DB connection uses a least-privilege SQL login. The connection secret is encrypted with DPAPI (LocalMachine). Only parameterised queries are used: EF Core, plus `FromSql` with interpolation. String-built SQL is never allowed. |
| NFR-SEC-02 | Cashier Windows accounts should be standard (non-admin) users. This is a deployment recommendation. |
| NFR-UX-01 | Arabic RTL. Touch targets are at least 56 px. Supports 1366×768 up to 1920×1080. The POS works with mouse, touch and keyboard (numeric keypad shortcuts). |
| NFR-UX-02 | Error messages are in plain Arabic and say what happened and what to do. Technical details go to the log, not to cashiers. |
| NFR-OPS-01 | Rolling file logs in `%ProgramData%\FishRestaurant\logs` (Serilog), 30 days retained. Unhandled exceptions are logged and shown. Exceptions are never swallowed. |
| NFR-MAINT-01 | Business logic lives only in the Domain and Application layers. ViewModels call application services. Unit-test coverage for financial and payroll calculation code is ≥ 90 % of lines. |
| NFR-COMP-01 | Windows 10 22H2 or Windows 11, x64. Self-contained .NET 10 deployment. SQL Server Express (version pinned in Phase 11). |

## 7. Assumptions (each can be reversed; review please)

| ID | Assumption |
|----|------------|
| A-01 | The Floor 1 cashier creates delivery orders (phone orders) as a takeaway variant. The manager and cashier can both assign drivers. |
| A-02 | Cooking fee (D-02): **one fee per distinct cooking method on the order**. Example: 1 KG بلطي grilled + 1 KG جمبري grilled = 1 «مشوي» fee; adding a fried item adds a «مقلي» fee. The fee is stored as a charge snapshot. *(Confirm: Q-A3.)* |
| A-03 | Raw-fish and takeaway meal purchases by the same customer are **separate orders and receipts** (the per-type reports stay clean). A shortcut "new order, same customer" helps. |
| A-04 | Floor 1 takeaway orders are sent to the kitchen **before** payment. The order cannot be handed over or closed until it is paid. (A "pay first" option is configurable.) |
| A-05 | Cashiers can apply discounts up to a configurable limit (default 0 % — every discount needs a manager). Charges are free for cashiers. |
| A-06 | Move and merge table are in v1. **Split bill** (separate checks per guest) is not in v1. Split *payment* is. |
| A-07 | Selling below zero stock is allowed and flagged. Real fish on the counter wins over system numbers. |
| A-08 | A refund does not return stock automatically. The manager chooses "return to stock" or "waste" for each line. |
| A-09 | The kitchen has **no screen** in v1. Ticket statuses are updated from the kitchen monitoring screen by authorized users, and are auto-completed when the order is paid. A kitchen display PC can be added later without schema changes. |
| A-10 | Weight is typed on a keypad. Scale integration comes later (FR-RF-07). |
| A-11 | Tax is off by default; the manager can turn it on (D-05). There is no service charge by default, but the model supports one (Q-A1). |
| A-12 | Western digits (0-9) are used in the UI and on receipts, as on the printed menu. |
| A-13 | The business-day cutoff is 05:00 local time. |
| A-14 | Menu prices include tax by default (`Tax.PricesIncludeTax` = on). Turning VAT on therefore doesn't change what customers pay, unless the manager switches to tax-exclusive pricing. |
| A-15 | One cash drawer per workstation. |

## 8. Edge cases to design and test for

| ID | Edge case | Handling |
|----|-----------|----------|
| EC-01 | Both cashiers open the same table at the same moment | The filtered unique index rejects the second one, which gets the message «الطاولة فُتحت بالفعل من محطة أخرى» (the table was already opened from another station) and the screen refreshes. |
| EC-02 | The network drops after "Pay" is clicked, so the result is unknown | Reconnect, then resend with the same idempotency key. The server returns the existing payment, so nothing is duplicated. |
| EC-03 | The kitchen printer is out of paper | The job fails, the attempt is logged, retries back off, and a red alert appears. After a paper change it retries on its own, or someone uses "reprint". |
| EC-04 | The PC2 agent is stopped or PC2 is off when Floor 1 sends takeaway | The job stays queued and the Floor 1 POS shows "kitchen printer offline". The manager can redirect the kitchen role to the Floor 1 printer (FR-PRN-07). |
| EC-05 | A price is changed while an order is open | Existing lines keep their price. Newly added lines use the new price. The receipt shows the per-line prices. |
| EC-06 | An InstaPay transfer never arrives | Cancel the pending payment, reopen the order as unpaid, then take cash or have the manager cancel or write it off with a reason. |
| EC-07 | An employee forgets to end their shift | Flagged `MissingClockOut` (FR-ATT-05). It is excluded from the payroll calculation until corrected, and the payroll run warns about unresolved records. |
| EC-08 | A sale at 00:30 | It belongs to the previous business date (BR-TIME-02). |
| EC-09 | Concurrent sales of the last kilo of a fish | The atomic stock update means both succeed (stock goes negative), get flagged, and show up in reconciliation (A-07). |
| EC-10 | A void on an item already being cooked | The VOID kitchen ticket is printed. The manager decides whether it is waste (stock is not returned). |
| EC-11 | A manager logs in on Floor 2 to check something | The cashier's cash session and attendance are untouched. The manager's actions are logged under the manager's user. |
| EC-12 | The DB schema is newer or older than the app (upgrade done on PC1 but not on PC2) | The app refuses to start, with the message «يجب تحديث البرنامج على هذا الجهاز» (the program must be updated on this computer). |
| EC-13 | The salary period start day is 31 | It is clamped to the last day of each month. |
| EC-14 | A cash session is left open over night | It is allowed but flagged on the dashboard. The next cashier can't open a session on that station until it is closed (a manager can force-close it with a count). |
| EC-15 | The receipt printer fails while paying | The payment is still committed (money already taken). The receipt job is `Failed` and can be reprinted from the order. |

## 9. Out of scope for v1 (unless the owner asks)
- Split bill per guest; reservations; loyalty; customer app or online ordering; a kitchen display screen (A-09); multi-branch; accounting integration; digital scale integration (FR-RF-07, prepared for); Egyptian Tax Authority e-receipt integration (**Q-A1 — could become mandatory**).
