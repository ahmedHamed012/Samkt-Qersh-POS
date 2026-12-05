# Main Business Workflows and State Machines

Status: **Draft, waiting for owner review**. IDs refer to [requirements](../architecture/01-requirements-specification.md).

---

## 1. Order state machine (all order types)

```mermaid
stateDiagram-v2
  [*] --> Open: create (DineIn opens table / F1 submit)
  Open --> Open: add/remove unsent lines · send round N · void sent line (perm)
  Open --> AwaitingPayment: print pre-bill / start payment
  AwaitingPayment --> Open: add more items (bill invalidated, reprint needed)
  AwaitingPayment --> PartiallyPaid: a payment Paid, balance > 0
  Open --> PartiallyPaid: payment Paid, balance > 0
  PartiallyPaid --> Paid: Σ Paid payments = Total
  AwaitingPayment --> Paid: Σ Paid = Total
  Open --> Paid: Σ Paid = Total (Floor 1 typical)
  Paid --> Closed: auto (immediately) — table freed, kitchen tickets auto-completed
  Open --> Cancelled: cancel (reason; perm if anything sent)
  AwaitingPayment --> Cancelled: cancel (perm + reason; pending InstaPay must be cancelled first)
  Closed --> Closed: refunds recorded separately (order stays Closed, RefundedTotal tracked)
  Cancelled --> [*]
  Closed --> [*]
```

- `IsOpen = 1` for Open, AwaitingPayment and PartiallyPaid.
- A **pending InstaPay payment** keeps the order in AwaitingPayment, and the table shows *Waiting for payment*.
- An order cannot be cancelled while it has Paid payments. Refund them first; refunds need a manager.

## 2. Floor 1: raw fish sale

```mermaid
sequenceDiagram
  autonumber
  actor C as Cashier F1
  participant UI as POS (Raw Fish tab)
  participant APP as OrderService / PaymentService
  participant DB as SQL Server
  C->>UI: tap «بلطي» → enter 1.250 kg
  UI->>UI: live total = round(1.250 × 120.00, 2) = 150.00 (domain calculator)
  C->>UI: choose preparation «مشوي» (fee 30.00 per order, D-02)
  C->>UI: (optional) name + phone — required because preparation chosen
  C->>UI: «إرسال / حفظ» (submit)
  UI->>APP: SubmitOrder(cmd, IdempotencyKey)
  APP->>APP: Demand(Orders.Create.RawFish) · station = Floor1 · validate
  APP->>DB: BEGIN TRAN
  APP->>DB: next DisplayNo (NumberSequences) · insert Order(RawFish) + lines (price snapshot)
  APP->>DB: insert OrderCharge(Cooking «مشوي», 30.00) — one per distinct cooking method (A-02)
  APP->>DB: stock: UPDATE InventoryItems SET Qty -= 1.250 OUTPUT … · insert InventoryMovement(Sale)
  APP->>DB: KitchenTicket(RawFishPrep) + PrintJob(Kitchen) — only lines with kitchen preparation
  APP->>DB: OrderStatusHistory · AuditLog (if discount)
  APP->>DB: COMMIT
  APP-->>UI: OrderDto (#1026, total 180.00)
  C->>UI: «دفع» → Cash 200 → change 20
  UI->>APP: PayCash(orderId, 200, key)
  APP->>DB: TRAN: Payment(Cash, Paid, session) · ReceiptNo · Order→Paid→Closed · PrintJob(Receipt F1) · COMMIT
```

If there is no preparation, there is no kitchen ticket. Submit and pay can be one action («دفع مباشر» — direct pay): the UI calls `SubmitAndPay`, which runs a single transaction.

## 3. Floor 1: takeaway / delivery

1. Takeaway tab → categories → items (variant / options / notes / qty) → optional customer → **Send to kitchen**. This creates the Order(Takeaway), round 1 ticket and kitchen print job in one transaction (A-04: sent before payment).
2. Payment (cash, or InstaPay → pending → confirm). The receipt prints on the Floor 1 printer.
3. **Delivery variant:** customer phone lookup → address → delivery fee as an `OrderCharge(Delivery)` → send to kitchen → assign driver (now or later) → payment is either:
   - paid at the counter, or
   - **COD**: on dispatch, a `Payment(Cash, Pending, CollectedBy=Driver)` is created. It becomes Paid at settlement or when the driver returns («تم التحصيل» — collected). It is never part of the cashier's drawer.

## 4. Floor 2: dine-in table lifecycle

```mermaid
sequenceDiagram
  autonumber
  actor C as Cashier F2
  participant UI as Table map / Order screen
  participant APP as Application services
  participant DB as SQL Server
  participant AG as Agent PC2 → Kitchen printer
  C->>UI: tap «طاولة 4» (Available)
  UI->>APP: OpenTable(4, customer?, key)
  APP->>DB: insert Order(DineIn, TableId=4, IsOpen=1)  ⟵ UX_Orders_Table_Open guards double-open (EC-01)
  C->>UI: add items (unsent, stored on order as KitchenState=Unsent)
  C->>UI: «إرسال للمطبخ»
  UI->>APP: SendRound(orderId, rowversion, key)
  APP->>DB: TRAN: lines→Sent(round 1) · KitchenTicket(New) · stock deduction per recipe · PrintJob(Kitchen) · COMMIT
  AG-->>DB: claims job → prints «داخلي – طاولة 4 – جولة 1»
  C->>UI: later add 2 drinks + 1 rice → send
  APP->>DB: TRAN: round 2 · KitchenTicket(Additional) — only the new lines
  C->>UI: «طباعة الفاتورة» → order AwaitingPayment (table red)
  C->>UI: «دفع» → InstaPay
  APP->>DB: Payment(InstaPay, Pending)
  Note over C: cashier checks the phone/bank app
  C->>UI: «تأكيد استلام المبلغ»
  APP->>DB: TRAN: Payment→Paid (ConfirmedBy, ConfirmedAt) · Order→Paid→Closed (IsOpen=0) · Receipt print job · audit
  UI->>UI: table 4 → Available on next poll (≤3 s) on all stations
```

Unsent lines are persisted (not only kept in UI memory). That means a cashier can leave and come back, and the table total on the map includes them. They become kitchen-visible only when sent.

## 5. Payment state machine

```mermaid
stateDiagram-v2
  [*] --> Pending: InstaPay created / COD dispatched
  [*] --> Paid: Cash at counter
  Pending --> Paid: explicit confirm (user, time recorded)
  Pending --> Cancelled: money not received (reason)
  Paid --> PartiallyRefunded: refund < amount (manager)
  Paid --> Refunded: refund = amount (manager)
  PartiallyRefunded --> Refunded
```

Revenue is counted when the payment is **Paid** (by `ConfirmedBusinessDate`) (BR-FIN-05).

## 6. Kitchen ticket lifecycle (separate from printing)

```mermaid
stateDiagram-v2
  [*] --> Pending
  Pending --> Preparing
  Preparing --> Ready
  Ready --> Completed
  Pending --> Completed: order paid & closed (auto, A-09)
  Preparing --> Completed: order closed (auto)
  Pending --> Cancelled: order cancelled / all lines voided
```

The print status lives on `PrintJobs`, one or more per ticket: Queued → Printing → Printed | Failed (→ reprint = new job).

## 7. Cash session (cashier operational shift)

```mermaid
stateDiagram-v2
  [*] --> Open: open with opening float (one per station)
  Open --> Open: payments, cash refunds, pay-in/out, expenses
  Open --> Closed: count cash → expected vs counted → difference → Z report printed
  Open --> ForceClosed: manager force-close (stale session, EC-14) with count & reason
```

**Logout ≠ close session ≠ end attendance** (BR-SHIFT-01). The header always shows: user (login), cash session status, and a link to the attendance screen.

## 8. Attendance

```mermaid
stateDiagram-v2
  [*] --> Open: Start shift (code + PIN), duplicate start → show existing
  Open --> Closed: End shift → WorkedHours computed
  Open --> MissingClockOut: open > 16 h (configurable) – flagged, never auto-closed
  MissingClockOut --> Corrected: manager sets clock-out + reason (AttendanceCorrections + audit)
  Closed --> Corrected: manager edits + reason
  Open --> Voided: manager voids erroneous record + reason
```

## 9. Inventory flows

| Flow | Movement(s) |
|------|-------------|
| Stock receipt confirmed | `Receipt +qty` per line; average cost updated: `newAvg = (oldQty×oldAvg + inQty×inCost)/(oldQty+inQty)` (if oldQty ≤ 0, use inCost) |
| Raw fish submitted | `Sale −weight` (recipe 1:1) |
| Kitchen round sent | `Sale −(qty × recipe qty)` per ingredient |
| Line voided after stock commit | No automatic return. The manager chooses `SaleReversal` (return to stock) or leaves it as consumed. The Waste report shows voids. |
| Order cancelled after stock commit | Same as above, per line |
| Refund with "return to stock" | `RefundReturn +qty` |
| Spoilage / waste | `Waste −qty` + reason (permission) |
| Manual adjustment | `Adjustment ±qty` + reason (permission) |
| Stock count confirmed | `CountCorrection ±variance` per line |

## 10. Payroll run

```mermaid
flowchart LR
  A[Select start day & period] --> B[Collect inputs: schedule, attendance (closed/corrected only), leave, adjustments, policy]
  B --> C{Unresolved MissingClockOut?}
  C -->|yes| W[Warn & list — manager fixes or proceeds with explicit acknowledgement]
  C -->|no| D[PayrollCalculator → lines per employee]
  W --> D
  D --> E[Draft: review breakdown, recalc allowed]
  E --> F[Approve → snapshot frozen]
  F --> G[Mark Paid (date, user)]
  F --> H[Corrections only via PayrollAdjustment → next run]
```

**Calculation sketch (configurable through the policy, all decimal):**
```
dailyRate      = MonthlySalary / ScheduledWorkingDaysInPeriod
hourlyRate     = dailyRate / ExpectedHoursPerDay              (basis 1)
absentDays     = ScheduledDays − WorkedDays − RecordedPaidLeave − OfficialHolidays
coveredByAllow = AbsenceConsumesLeaveFirst ? min(absentDays, RemainingAllowance) : 0
unpaidDays     = absentDays − coveredByAllow + RecordedUnpaidLeave
absenceDeduct  = DeductUnpaidAbsence ? unpaidDays × dailyRate : 0
missingHours   = max(0, Σ(expected hours on worked days) − Σ worked hours − tolerance)
hoursDeduct    = DeductMissingHours ? missingHours × hourlyRate : 0
net            = Base − absenceDeduct − hoursDeduct − otherDeductions − advances + bonuses (+ overtime if enabled)
```
Each term becomes a `PayrollRecordLine` with its `FormulaText` (e.g. «3 أيام × 266.67 = 800.00»).

## 11. Driver settlement

```mermaid
flowchart LR
  A[Driver returns] --> B[Open settlement: list Delivered COD assignments not yet settled]
  B --> C[Expected cash = Σ CashToCollect − commission if paid from cash]
  C --> D[Enter amount handed over]
  D --> E[Difference recorded; COD payments → Paid; assignments linked to settlement]
  E --> F[Print settlement slip; audit]
```

## 12. Business day and closing

- The business date is computed for every transaction (cutoff 05:00 by default).
- The optional "End of day" report (manager) shows: sales by type, collections by method, pending InstaPay, open orders still on tables, open cash sessions, open attendance, failed prints, and last backup. It is a check-list; it does not lock data.
