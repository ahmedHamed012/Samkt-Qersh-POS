# Database Design and ERD

Status: **Draft, waiting for owner review**. Target: SQL Server Express (one database, `FishRestaurant`), EF Core Code-First.

## 1. Conventions

| Topic | Rule |
|-------|------|
| Keys | `int IDENTITY` clustered PKs. Use `bigint` for high-volume ledgers (InventoryMovements, AuditLogs, PrintJobAttempts, OrderStatusHistory). GUIDs are used only for idempotency keys, never as clustered keys. |
| Money | `decimal(18,2)`, EGP. |
| Quantity / weight | `decimal(18,3)` (grams precision for KG). |
| Rates / percentages | `decimal(9,4)` (e.g. 12.5000 %). |
| Time | `datetime2(3)` in **UTC**, suffix `Utc`. Plus `BusinessDate date` where reporting needs it. |
| Text | `nvarchar` everywhere (Arabic). The database uses collation `Arabic_100_CI_AI` (case- and accent-insensitive search; note: alef/hamza variants are *not* unified by AI and need a normalised search column, see §6). |
| Concurrency | A `RowVersion rowversion` column on aggregate roots that get edited (Orders, DiningTables, Products, ProductVariants, InventoryItems, CashSessions, PayrollRuns, ApplicationSettings, Employees, Users). |
| Soft delete | Master data uses `IsActive` (deactivate, keep referenced history). Transactional rows are **never** deleted. Voids and cancellations are status changes. |
| Snapshots | Transaction rows copy the names and prices they need for printing and reporting (e.g. `ProductNameAr`, `UnitPrice`), so later master-data changes cannot change history. |
| Audit columns | `CreatedAtUtc`, `CreatedByUserId` on everything. Where a row can be edited, also `UpdatedAtUtc` and `UpdatedByUserId`. |
| Enums | Stored as `tinyint` with a CHECK constraint. The meaning lives in code. Each value is documented below. |
| Delete behaviour | FKs default to `NO ACTION` (Restrict). Cascade is used only for owned children of draft documents (e.g. recipe lines). |

## 2. Module overview

```mermaid
flowchart LR
  IAM[Identity & Stations] --> SALES[Sales]
  CAT[Catalog] --> SALES
  CAT --> INV[Inventory]
  SALES --> PAY[Payments & Cash]
  SALES --> KIT[Kitchen]
  KIT --> PRN[Printing]
  PAY --> PRN
  SALES --> INV
  SALES --> DLV[Delivery]
  PAY --> DLV
  IAM --> WF[Workforce & Payroll]
  ALL[(All modules)] --> AUD[AuditLogs]
```

## 3. Identity, stations and configuration

```mermaid
erDiagram
  Users ||--o{ UserRoles : has
  Roles ||--o{ UserRoles : grants
  Roles ||--o{ RolePermissions : has
  Permissions ||--o{ RolePermissions : in
  Users |o--o| Employees : "is (optional)"
  Users ||--o{ UserSessions : opens
  Workstations ||--o{ UserSessions : on
  Workstations ||--o{ PrinterConfigurations : hosts

  Users {
    int Id PK
    nvarchar Username UK
    nvarchar DisplayName
    nvarchar PasswordHash
    nvarchar OverridePinHash "nullable, managers"
    int EmployeeId FK "nullable"
    bit IsActive
    int FailedLoginCount
    datetime2 LockoutEndUtc "nullable"
    datetime2 LastLoginUtc
    rowversion RowVersion
  }
  Roles {
    int Id PK
    nvarchar Code UK "Manager, Cashier"
    nvarchar NameAr
  }
  Permissions {
    int Id PK
    nvarchar Code UK "e.g. Orders.Cancel"
    nvarchar DescriptionAr
  }
  UserRoles {
    int UserId PK
    int RoleId PK
  }
  RolePermissions {
    int RoleId PK
    int PermissionId PK
  }
  UserSessions {
    bigint Id PK
    int UserId FK
    int WorkstationId FK
    datetime2 LoginUtc
    datetime2 LogoutUtc "nullable"
    tinyint EndReason "Logout, Timeout, Crash(inferred)"
  }
  Workstations {
    int Id PK
    nvarchar Name "Floor 1 / Floor 2"
    tinyint StationType "1=Floor1RawTakeaway 2=Floor2Indoor"
    nvarchar MachineName
    bit IsPrimary
    datetime2 AgentHeartbeatUtc
    nvarchar AgentVersion
    nvarchar AppVersion
    bit IsActive
  }
  ApplicationSettings {
    int Id PK
    nvarchar Key UK "e.g. Restaurant.NameAr"
    nvarchar Value "JSON or scalar"
    nvarchar ValueType
    rowversion RowVersion
  }
  SchemaInfo {
    int Id PK
    int SchemaVersion
    nvarchar MinAppVersion
    nvarchar LastMigrationId
    datetime2 AppliedAtUtc
  }
  NumberSequences {
    nvarchar Name PK "OrderDisplay, Receipt, ..."
    date BusinessDate PK "1900-01-01 for global sequences"
    int LastValue
  }
```

The restaurant profile (name, logo blob, address, phones, footer, currency, business-day cutoff, discount limits, the `Tax.*` settings from FR-SET-03, ...) is stored as **typed settings**. `Categories` and `Products` each have an `IsTaxExempt bit`; a product inherits its category's value unless it overrides it. The logo goes in a separate `BinaryAssets` table (Id, Kind, ContentType, Data varbinary(max), Sha256), so that every station and agent can print it without file shares.

## 4. Catalog

```mermaid
erDiagram
  Categories ||--o{ Products : contains
  Products ||--o{ ProductVariants : "has (≥1, default variant)"
  ProductVariants ||--o{ ProductPriceHistory : "price changes"
  Products ||--o{ ProductOptionGroupLinks : uses
  OptionGroups ||--o{ ProductOptionGroupLinks : linked
  OptionGroups ||--o{ Options : contains
  ProductVariants ||--o| Recipes : "consumes"
  Recipes ||--o{ RecipeLines : has
  InventoryItems ||--o{ RecipeLines : "ingredient"
  PreparationMethods ||--o{ PreparationMethodPriceHistory : "fee changes"

  Categories {
    int Id PK
    nvarchar NameAr
    nvarchar NameEn "nullable"
    int SortOrder
    nvarchar ColorHex
    tinyint ChannelMask "bit flags RawFish=1 Takeaway=2 DineIn=4 Delivery=8"
    bit IsActive
  }
  Products {
    int Id PK
    int CategoryId FK
    nvarchar NameAr
    nvarchar NameEn
    nvarchar SearchName "normalised Arabic"
    tinyint UnitOfMeasure "1=KG 2=Piece 3=Plate 4=Portion 5=Liter"
    bit SoldByWeight
    bit RequiresKitchen
    bit TrackInventory
    bit AllowOpenPrice
    bit AllowsPreparation "raw fish: cleaning/marinate/cook"
    tinyint ChannelMask
    int SortOrder
    bit IsActive
    rowversion RowVersion
  }
  ProductVariants {
    int Id PK
    int ProductId FK
    nvarchar NameAr "default = empty / e.g. بلدي, فرنساوي, كبير"
    decimal Price "18,2 current price"
    bit IsDefault
    int SortOrder
    bit IsActive
    rowversion RowVersion
  }
  ProductPriceHistory {
    int Id PK
    int ProductVariantId FK
    decimal OldPrice
    decimal NewPrice
    datetime2 ChangedAtUtc
    int ChangedByUserId FK
    nvarchar Reason "nullable"
  }
  OptionGroups {
    int Id PK
    nvarchar NameAr "الصوص, نوع المكرونة"
    bit IsRequired
    tinyint MinSelect
    tinyint MaxSelect
  }
  Options {
    int Id PK
    int OptionGroupId FK
    nvarchar NameAr
    decimal PriceDelta "default 0"
    bit IsActive
  }
  ProductOptionGroupLinks {
    int ProductId PK
    int OptionGroupId PK
    int SortOrder
  }
  PreparationMethods {
    int Id PK
    nvarchar NameAr "تنظيف, تتبيل, مشوي, مقلي, صيادية, سنجاري..."
    tinyint Kind "1=Cleaning 2=Marination 3=Cooking"
    decimal FixedFeePerOrder "D-02"
    bit RequiresKitchen
    bit IsActive
  }
  PreparationMethodPriceHistory {
    int Id PK
    int PreparationMethodId FK
    decimal OldFee
    decimal NewFee
    datetime2 ChangedAtUtc
    int ChangedByUserId FK
  }
  Recipes {
    int Id PK
    int ProductVariantId FK "UK"
    datetime2 UpdatedAtUtc
  }
  RecipeLines {
    int Id PK
    int RecipeId FK
    int InventoryItemId FK
    decimal QuantityPerUnit "18,3 in item base unit"
  }
```

Design notes:
- **Every product has at least one variant.** Simple products have exactly one default variant. Prices live on the variant, so price history, order lines and recipes all point to `ProductVariantId` in one uniform way. The UI hides variants when there is only one.
- Raw-fish product example: `بلطي`, `SoldByWeight=1`, `UnitOfMeasure=KG`, `AllowsPreparation=1`. Its recipe is one line: `InventoryItem بلطي × 1.000`.

## 5. Sales, tables and customers

```mermaid
erDiagram
  DiningTables ||--o{ Orders : "serves (dine-in)"
  TableZones ||--o{ DiningTables : groups
  Customers |o--o{ Orders : "optional link"
  Workstations ||--o{ Orders : "created on"
  Users ||--o{ Orders : "created by"
  Orders ||--o{ OrderLines : has
  OrderLines ||--o{ OrderLineOptions : "selected options (snapshot)"
  Orders ||--o{ OrderDiscounts : has
  Orders ||--o{ OrderCharges : has
  Orders ||--o{ OrderStatusHistory : logs
  Orders ||--o{ Payments : "paid by"
  Orders ||--o| DeliveryAssignments : "if delivery"
  PreparationMethods |o--o{ OrderLines : "raw fish prep"

  TableZones {
    int Id PK
    nvarchar NameAr
    int SortOrder
  }
  DiningTables {
    int Id PK
    int ZoneId FK
    nvarchar Number UK "display label"
    int Seats
    int GridRow
    int GridColumn
    bit IsActive
    rowversion RowVersion
  }
  Customers {
    int Id PK
    nvarchar Phone "indexed, normalised 01xxxxxxxxx"
    nvarchar Name
    nvarchar Address "nullable"
    datetime2 CreatedAtUtc
  }
  Orders {
    int Id PK
    bigint OrderNo UK "global sequence"
    int DisplayNo "daily, per business date"
    nvarchar ReceiptNo "nullable until paid, UK"
    tinyint OrderType "1=RawFish 2=Takeaway 3=Delivery 4=DineIn"
    tinyint Status "see state machine"
    bit IsOpen "1 until Closed/Cancelled; filtered UX on TableId"
    date BusinessDate
    int WorkstationId FK
    int TableId FK "nullable, DineIn only"
    int CustomerId FK "nullable"
    nvarchar CustomerName "snapshot"
    nvarchar CustomerPhone "snapshot"
    nvarchar DeliveryAddress "snapshot, nullable"
    decimal Subtotal
    decimal DiscountTotal
    decimal ChargeTotal
    decimal TaxTotal
    bit TaxEnabled "snapshot of settings at creation"
    decimal TaxRatePercent "9,4 snapshot"
    bit PricesIncludeTax "snapshot"
    decimal TaxableBase
    decimal Total
    decimal PaidTotal "sum of Paid payments - refunds"
    int CreatedByUserId FK
    datetime2 CreatedAtUtc
    int ClosedByUserId FK "cashier who completed payment"
    datetime2 ClosedAtUtc
    datetime2 BillPrintedAtUtc "pre-bill → Waiting for payment"
    int CancelledByUserId FK
    nvarchar CancelReason
    uniqueidentifier IdempotencyKey UK
    rowversion RowVersion
  }
  OrderLines {
    int Id PK
    int OrderId FK
    int LineNo
    int ProductVariantId FK
    nvarchar ProductNameAr "snapshot"
    nvarchar VariantNameAr "snapshot"
    tinyint UnitOfMeasure "snapshot"
    decimal Quantity "18,3 (weight for KG)"
    decimal UnitPrice "snapshot"
    decimal OptionsUnitDelta "snapshot sum"
    decimal LineDiscount
    decimal LineTotal
    nvarchar Notes
    int PreparationMethodId FK "nullable, raw fish"
    nvarchar PreparationNameAr "snapshot"
    bit IsTaxExempt "snapshot from product or category"
    tinyint KitchenState "0=NotRequired 1=Unsent 2=Sent 3=Voided"
    int KitchenRound "nullable, round in which it was sent"
    bit IsVoided
    int VoidedByUserId FK
    int VoidAuthorizedByUserId FK
    nvarchar VoidReason
    bit StockCommitted "deduction done"
    datetime2 CreatedAtUtc
    int CreatedByUserId FK
  }
  OrderLineOptions {
    int Id PK
    int OrderLineId FK
    int OptionId FK
    nvarchar OptionNameAr "snapshot"
    decimal PriceDelta "snapshot"
  }
  OrderDiscounts {
    int Id PK
    int OrderId FK
    tinyint Kind "1=Percent 2=Amount"
    decimal Value
    decimal Amount "computed, snapshot"
    nvarchar Reason
    int AppliedByUserId FK
    int AuthorizedByUserId FK "manager override, nullable"
    datetime2 CreatedAtUtc
    bit IsRemoved
  }
  OrderCharges {
    int Id PK
    int OrderId FK
    tinyint ChargeType "1=Cooking 2=Delivery 3=Service 4=Other"
    int PreparationMethodId FK "Cooking only"
    nvarchar DescriptionAr
    tinyint Kind "1=Percent 2=Amount"
    decimal Value
    decimal Amount
    int AppliedByUserId FK
    bit IsRemoved
  }
  OrderStatusHistory {
    bigint Id PK
    int OrderId FK
    tinyint FromStatus
    tinyint ToStatus
    int UserId FK
    int WorkstationId FK
    datetime2 AtUtc
    nvarchar Note
  }
```

Key constraints and indexes:
- `UX_Orders_Table_Open` → `UNIQUE (TableId) WHERE IsOpen = 1 AND TableId IS NOT NULL` (BR-CONC-01).
- `UX_Orders_Display` → `UNIQUE (BusinessDate, DisplayNo)`.
- `IX_Orders_BusinessDate_Type_Status` (INCLUDE Total, PaidTotal) for reports and dashboard.
- `CK_Orders_DineInTable` → `OrderType <> 4 OR TableId IS NOT NULL`.
- The `Subtotal`… `Total` columns are a **persisted snapshot**. Every write recalculates them through `OrderTotalsCalculator`, and an integration test checks that they equal the sum of the lines, discounts and charges.

## 6. Payments, cash sessions and refunds

```mermaid
erDiagram
  Orders ||--o{ Payments : has
  Payments ||--o{ PaymentTransactions : "ledger"
  CashSessions ||--o{ Payments : "collected in"
  CashSessions ||--o{ CashMovements : has
  Workstations ||--o{ CashSessions : drawer
  Users ||--o{ CashSessions : cashier
  Payments ||--o{ Refunds : "refunded by"
  Refunds ||--o{ RefundLines : "lines (optional)"

  Payments {
    int Id PK
    int OrderId FK
    tinyint Method "1=Cash 2=InstaPay"
    tinyint Status "1=Pending 2=Paid 3=Cancelled 4=Refunded 5=PartiallyRefunded"
    tinyint CollectedBy "1=Counter 2=Driver"
    decimal Amount
    decimal TenderedAmount "cash only"
    decimal ChangeAmount "cash only"
    int CashSessionId FK "nullable when CollectedBy=Driver"
    int DriverId FK "nullable"
    int CreatedByUserId FK
    datetime2 CreatedAtUtc
    int ConfirmedByUserId FK "InstaPay; = creator for cash"
    datetime2 ConfirmedAtUtc "money actually received"
    date ConfirmedBusinessDate "revenue date"
    nvarchar InstaPayReference
    int CancelledByUserId FK
    nvarchar CancelReason
    uniqueidentifier IdempotencyKey UK
  }
  PaymentTransactions {
    bigint Id PK
    int PaymentId FK
    tinyint Type "1=Created 2=Confirmed 3=Cancelled 4=Refund"
    decimal Amount
    int UserId FK
    datetime2 AtUtc
    nvarchar Note
  }
  Refunds {
    int Id PK
    int PaymentId FK
    int OrderId FK
    decimal Amount
    tinyint Method "same as payment or Cash"
    int CashSessionId FK "where cash left the drawer"
    nvarchar Reason
    int RequestedByUserId FK
    int AuthorizedByUserId FK
    datetime2 CreatedAtUtc
    date BusinessDate
    uniqueidentifier IdempotencyKey UK
  }
  RefundLines {
    int Id PK
    int RefundId FK
    int OrderLineId FK
    decimal Quantity
    decimal Amount
    tinyint StockAction "0=None 1=ReturnToStock 2=Waste"
  }
  CashSessions {
    int Id PK
    int WorkstationId FK
    int CashierUserId FK
    date BusinessDate
    datetime2 OpenedAtUtc
    decimal OpeningFloat
    datetime2 ClosedAtUtc "nullable; filtered UX per station when null"
    int ClosedByUserId FK
    decimal ExpectedCash "snapshot at close"
    decimal CountedCash
    decimal Difference
    nvarchar CloseNote
    tinyint Status "1=Open 2=Closed 3=ForceClosed"
    uniqueidentifier CloseIdempotencyKey
    rowversion RowVersion
  }
  CashMovements {
    int Id PK
    int CashSessionId FK
    tinyint Type "1=PayIn 2=PayOut 3=Expense"
    decimal Amount
    int ExpenseCategoryId FK "nullable"
    nvarchar Reason
    int UserId FK
    datetime2 AtUtc
  }
  ExpenseCategories {
    int Id PK
    nvarchar NameAr
    bit IsActive
  }
```

Rules:
- Cash payment: `Status=Paid` immediately, with `ConfirmedAtUtc = CreatedAtUtc`.
- InstaPay: `Pending` until the explicit confirmation.
- **Revenue and collection reports use `ConfirmedBusinessDate` for Paid payments.** Pending payments are reported separately (BR-FIN-05).
- Expected cash for a session = `OpeningFloat + Σ Cash Paid (CollectedBy=Counter) − Σ cash Refunds + Σ PayIn − Σ PayOut − Σ Expense`.
- Arabic search: `Products.SearchName` and `Customers.Phone` are normalised in code (أ/إ/آ→ا, ة→ه, ى→ي, digits Arabic-Indic→Western).

## 7. Kitchen and printing

```mermaid
erDiagram
  Orders ||--o{ KitchenTickets : produces
  KitchenTickets ||--o{ KitchenTicketLines : has
  OrderLines ||--o{ KitchenTicketLines : "printed as"
  KitchenTickets ||--o{ KitchenTicketStatusHistory : logs
  PrinterConfigurations ||--o{ PrintJobs : targets
  PrintJobs ||--o{ PrintJobAttempts : tries
  KitchenTickets |o--o{ PrintJobs : "printed via"
  Orders |o--o{ PrintJobs : "receipts / bills"

  KitchenTickets {
    int Id PK
    int OrderId FK
    int Round "1 = new, 2+ = additional"
    tinyint TicketType "1=New 2=Additional 3=Void"
    tinyint SourceType "1=Indoor 2=Takeaway 3=RawFishPrep 4=Delivery"
    nvarchar HeaderTextAr "snapshot e.g. داخلي – طاولة 4"
    tinyint Status "1=Pending 2=Preparing 3=Ready 4=Completed 5=Cancelled"
    datetime2 CreatedAtUtc
    int CreatedByUserId FK
    uniqueidentifier IdempotencyKey UK
  }
  KitchenTicketLines {
    int Id PK
    int KitchenTicketId FK
    int OrderLineId FK
    nvarchar ItemTextAr "snapshot: name + variant + options"
    decimal Quantity
    tinyint UnitOfMeasure
    nvarchar PreparationAr
    nvarchar Notes
  }
  KitchenTicketStatusHistory {
    bigint Id PK
    int KitchenTicketId FK
    tinyint FromStatus
    tinyint ToStatus
    int UserId FK
    datetime2 AtUtc
  }
  PrinterConfigurations {
    int Id PK
    tinyint Role "1=Floor1Receipt 2=Floor2Receipt 3=Kitchen"
    int HostWorkstationId FK
    nvarchar WindowsPrinterName
    tinyint PaperWidthMm "58 or 80"
    int DotsPerLine "384 / 576 / custom"
    tinyint Mode "1=EscPosRaster 2=WindowsDriver"
    bit AutoCut
    bit OpenDrawerOnCash
    tinyint Copies
    int RedirectToPrinterId FK "nullable, temporary fallback"
    bit IsActive
  }
  PrintJobs {
    bigint Id PK
    int PrinterConfigurationId FK "resolved at enqueue"
    tinyint DocumentType "1=Receipt 2=PreBill 3=KitchenTicket 4=CashSessionReport 5=Test 6=DriverSettlement"
    int OrderId FK "nullable"
    int KitchenTicketId FK "nullable"
    int ReferenceId "other docs"
    nvarchar PayloadJson "document model snapshot"
    bit IsCopy
    tinyint Status "1=Queued 2=Printing 3=Printed 4=Failed 5=Cancelled"
    int AttemptCount
    datetime2 NextAttemptUtc
    nvarchar ClaimedByMachine
    datetime2 ClaimedAtUtc
    datetime2 PrintedAtUtc
    nvarchar LastError
    int RequestedByUserId FK
    datetime2 CreatedAtUtc
  }
  PrintJobAttempts {
    bigint Id PK
    bigint PrintJobId FK
    datetime2 StartedAtUtc
    datetime2 EndedAtUtc
    bit Succeeded
    nvarchar Error
    nvarchar MachineName
  }
```

- The agent claims jobs with: `UPDATE TOP (5) PrintJobs WITH (UPDLOCK, READPAST, ROWLOCK) SET Status=2, ClaimedBy…, ClaimedAt… OUTPUT inserted.* WHERE Status IN (1) AND NextAttemptUtc <= SYSUTCDATETIME() AND PrinterConfigurationId IN (@mine)`. Jobs that stay in `Printing` longer than 2 minutes (agent crash) are returned to `Queued`.
- `PayloadJson` is a snapshot of the document model. A reprint renders exactly what was originally printed, plus the COPY banner.

## 8. Inventory

```mermaid
erDiagram
  InventoryCategories ||--o{ InventoryItems : groups
  InventoryItems ||--o{ InventoryMovements : ledger
  Suppliers |o--o{ StockReceipts : supplies
  StockReceipts ||--o{ StockReceiptLines : has
  InventoryItems ||--o{ StockReceiptLines : received
  StockCounts ||--o{ StockCountLines : has
  InventoryItems ||--o{ StockCountLines : counted

  InventoryItems {
    int Id PK
    int CategoryId FK
    nvarchar NameAr
    tinyint BaseUnit "KG, Piece, Liter, ..."
    decimal QuantityOnHand "18,3 — changed ONLY with a movement"
    decimal MinimumQuantity
    decimal AverageUnitCost "18,4 moving average"
    bit IsActive
    rowversion RowVersion
  }
  InventoryMovements {
    bigint Id PK
    int InventoryItemId FK
    tinyint MovementType "1=Receipt 2=Sale 3=SaleReversal 4=Waste 5=Adjustment 6=CountCorrection 7=RefundReturn"
    decimal QuantityBefore
    decimal QuantityDelta "signed"
    decimal QuantityAfter
    decimal UnitCost "snapshot"
    int OrderLineId FK "nullable"
    int StockReceiptLineId FK "nullable"
    int StockCountLineId FK "nullable"
    int RefundLineId FK "nullable"
    nvarchar Reason "required for Waste/Adjustment"
    int UserId FK
    datetime2 AtUtc
    date BusinessDate
  }
  Suppliers {
    int Id PK
    nvarchar NameAr
    nvarchar Phone
    nvarchar Notes
    bit IsActive
  }
  StockReceipts {
    int Id PK
    int SupplierId FK "nullable"
    nvarchar SupplierInvoiceNo
    date ReceivedDate
    tinyint Status "1=Draft 2=Confirmed 3=Voided"
    decimal TotalCost
    int CreatedByUserId FK
    int ConfirmedByUserId FK
    datetime2 ConfirmedAtUtc
    nvarchar Notes
  }
  StockReceiptLines {
    int Id PK
    int StockReceiptId FK
    int InventoryItemId FK
    decimal Quantity
    decimal UnitCost
    decimal LineCost
  }
  StockCounts {
    int Id PK
    date CountDate
    tinyint Status "Draft, Confirmed"
    int CreatedByUserId FK
    int ConfirmedByUserId FK
    nvarchar Notes
  }
  StockCountLines {
    int Id PK
    int StockCountId FK
    int InventoryItemId FK
    decimal SystemQuantity "snapshot at count"
    decimal CountedQuantity
    decimal Variance
    nvarchar Reason
  }
```

- `CK_InventoryMovements_Math`: `QuantityAfter = QuantityBefore + QuantityDelta`.
- Integration test invariant: `QuantityOnHand = Σ QuantityDelta` for every item.
- The brief's "StockAdjustments" table is merged into `InventoryMovements` (types Adjustment and Waste, with a reason). A separate document table would duplicate the ledger.

## 9. Delivery

```mermaid
erDiagram
  DeliveryDrivers ||--o{ DeliveryAssignments : takes
  Orders ||--o| DeliveryAssignments : "delivered by"
  DeliveryDrivers ||--o{ DriverSettlements : settles
  DriverSettlements ||--o{ DeliveryAssignments : "covers"
  DeliveryDrivers }o--o| DriverCommissionRules : uses

  DeliveryDrivers {
    int Id PK
    nvarchar Name
    nvarchar Phone
    nvarchar NationalId "nullable"
    nvarchar VehicleNotes
    int CommissionRuleId FK "nullable → global default"
    bit IsActive
  }
  DriverCommissionRules {
    int Id PK
    nvarchar NameAr
    tinyint Kind "0=None 1=FixedPerDelivery 2=PercentOfDeliveryFee 3=PercentOfOrder"
    decimal Value
  }
  DeliveryAssignments {
    int Id PK
    int OrderId FK "UK"
    int DriverId FK
    tinyint Status "1=Assigned 2=OutForDelivery 3=Delivered 4=Cancelled 5=Returned"
    datetime2 AssignedAtUtc
    datetime2 DispatchedAtUtc
    datetime2 DeliveredAtUtc
    datetime2 CancelledAtUtc
    nvarchar CancelReason
    decimal OrderTotalSnapshot
    decimal DeliveryFeeSnapshot
    decimal CommissionAmount "computed at Delivered"
    decimal CashToCollect "COD amount"
    int SettlementId FK "nullable until settled"
    int AssignedByUserId FK
  }
  DriverSettlements {
    int Id PK
    int DriverId FK
    date BusinessDate
    decimal ExpectedCash
    decimal CommissionTotal
    decimal AmountHandedOver
    decimal Difference
    nvarchar Note
    int SettledByUserId FK
    datetime2 SettledAtUtc
  }
```

## 10. Workforce: employees, attendance, leave and payroll

```mermaid
erDiagram
  Employees ||--o{ AttendanceRecords : clocks
  AttendanceRecords ||--o{ AttendanceCorrections : corrected
  Employees ||--o{ LeaveRecords : takes
  Employees }o--|| PayrollPolicies : "follows"
  Employees ||--o{ EmployeeSchedules : "works (weekday rows)"
  PayrollRuns ||--o{ PayrollRecords : contains
  Employees ||--o{ PayrollRecords : paid
  PayrollRecords ||--o{ PayrollRecordLines : breakdown
  PayrollRecords ||--o{ PayrollAdjustments : "corrected by (later)"
  Employees ||--o{ PayrollAdjustments : "bonuses / deductions / advances"

  Employees {
    int Id PK
    nvarchar EmployeeCode UK
    nvarchar FullName
    nvarchar JobTitle
    nvarchar Phone
    nvarchar AttendancePinHash
    decimal MonthlySalary
    decimal ExpectedHoursPerDay "e.g. 10.00"
    decimal MonthlyLeaveAllowanceDays
    tinyint SalaryPeriodStartDay "1..31"
    int PayrollPolicyId FK
    date EmploymentStartDate
    date EmploymentEndDate "nullable"
    bit IsActive
    rowversion RowVersion
  }
  EmployeeSchedules {
    int Id PK
    int EmployeeId FK
    tinyint DayOfWeek
    bit IsWorkingDay
    time ExpectedStart "nullable → late arrival calc"
    decimal ExpectedHours
  }
  AttendanceRecords {
    int Id PK
    int EmployeeId FK
    date BusinessDate
    datetime2 ClockInUtc
    datetime2 ClockOutUtc "nullable; filtered UX one-open-per-employee"
    int ClockInWorkstationId FK
    int ClockOutWorkstationId FK
    decimal WorkedHours "computed at clock-out, 18,2"
    tinyint Status "1=Open 2=Closed 3=MissingClockOut 4=Corrected 5=Voided"
    bit IsVoided
  }
  AttendanceCorrections {
    int Id PK
    int AttendanceRecordId FK
    datetime2 OldClockInUtc
    datetime2 OldClockOutUtc
    datetime2 NewClockInUtc
    datetime2 NewClockOutUtc
    nvarchar Reason
    int CorrectedByUserId FK
    datetime2 AtUtc
  }
  LeaveRecords {
    int Id PK
    int EmployeeId FK
    date FromDate
    date ToDate
    tinyint LeaveType "1=Annual/Paid 2=Unpaid 3=Sick 4=Official holiday"
    decimal Days
    nvarchar Notes
    int ApprovedByUserId FK
    bit IsCancelled
  }
  PayrollPolicies {
    int Id PK
    nvarchar NameAr
    bit DeductMissingHours
    tinyint HourlyRateBasis "1=Salary/(scheduled days×hours in period) 2=Salary/30/hoursPerDay"
    bit DeductUnpaidAbsence
    bit AbsenceConsumesLeaveFirst
    int LateGraceMinutes
    bit PayOvertime
    decimal OvertimeMultiplier
    decimal MissingHoursToleranceHours "per period"
    tinyint RoundingMode
  }
  PayrollRuns {
    int Id PK
    date PeriodStart
    date PeriodEnd
    date PaymentDate
    tinyint Status "1=Draft 2=Approved 3=Paid 4=Voided"
    int ApprovedByUserId FK
    datetime2 ApprovedAtUtc
    rowversion RowVersion
  }
  PayrollRecords {
    int Id PK
    int PayrollRunId FK
    int EmployeeId FK
    nvarchar InputsSnapshotJson "attendance/leave/policy/salary used"
    decimal BaseSalary
    int ScheduledDays
    int WorkedDays
    decimal LeaveAllowance
    decimal PaidLeaveUsed
    decimal UnpaidLeaveDays
    decimal ExpectedHours
    decimal WorkedHours
    decimal MissingHours
    decimal TotalDeductions
    decimal TotalAdditions
    decimal NetSalary
  }
  PayrollRecordLines {
    int Id PK
    int PayrollRecordId FK
    tinyint LineType "Base, AbsenceDeduction, MissingHoursDeduction, Bonus, OtherDeduction, AdvanceRepayment, Overtime, Adjustment"
    nvarchar DescriptionAr
    decimal Quantity
    decimal Rate
    decimal Amount "signed"
    nvarchar FormulaText
  }
  PayrollAdjustments {
    int Id PK
    int EmployeeId FK
    tinyint Type "Bonus, Deduction, Advance, CorrectionOfApproved"
    decimal Amount
    date EffectiveDate
    int CorrectsPayrollRecordId FK "nullable"
    int AppliedInPayrollRecordId FK "nullable until consumed"
    nvarchar Reason
    int CreatedByUserId FK
  }
```

- Because each employee has their own salary start day, a `PayrollRun` covers one (start, end) window and includes every employee whose start day matches. Runs for other start days are separate.
- After `Approved`, DB permissions + domain guard make `PayrollRecords`/`Lines` read-only for the app role (enforced in code; triggers optional in Phase 9).

## 11. Audit and maintenance

```mermaid
erDiagram
  AuditLogs {
    bigint Id PK
    datetime2 AtUtc
    int UserId FK "nullable (system/agent)"
    int AuthorizedByUserId FK "manager override"
    int WorkstationId FK
    nvarchar Action "e.g. Price.Changed"
    nvarchar EntityType
    nvarchar EntityId
    nvarchar OldValuesJson
    nvarchar NewValuesJson
    nvarchar Reason
    uniqueidentifier CorrelationId
  }
  BackupRecords {
    int Id PK
    datetime2 StartedAtUtc
    datetime2 FinishedAtUtc
    tinyint Trigger "Manual, Scheduled, PreUpgrade, PreRestore"
    nvarchar FilePath
    bigint SizeBytes
    bit Verified
    nvarchar CopiedTo
    bit CopySucceeded
    tinyint Status "Succeeded, Failed"
    nvarchar Error
    int RequestedByUserId FK
  }
  RestoreRecords {
    int Id PK
    datetime2 AtUtc
    nvarchar SourceFile
    int SafetyBackupId FK
    int UserId FK
    tinyint Status
    nvarchar Error
  }
```

- `IX_AuditLogs_Entity (EntityType, EntityId, AtUtc)` and `IX_AuditLogs_AtUtc`.
- DENY UPDATE/DELETE for the app role on `AuditLogs`, `InventoryMovements`, `PaymentTransactions`, `OrderStatusHistory`, `KitchenTicketStatusHistory`, `PrintJobAttempts`, `ProductPriceHistory`, `AttendanceCorrections`.

## 12. Mapping of the brief's suggested tables

| Brief | Decision |
|-------|----------|
| Users / Roles / UserRoles / Permissions / RolePermissions | Kept. |
| Employees, EmployeeAttendance | `Employees`, `AttendanceRecords` (+ `AttendanceCorrections`, `EmployeeSchedules`). |
| EmployeeShifts | **Split**: attendance = `AttendanceRecords`, cashier operational shift = `CashSessions` (BR-SHIFT-01). |
| EmployeeLeave | `LeaveRecords`. |
| PayrollPeriods / PayrollRecords / PayrollAdjustments | `PayrollRuns` / `PayrollRecords` + `PayrollRecordLines` / `PayrollAdjustments` (+ `PayrollPolicies`). |
| Categories / Products / ProductPriceHistory | Kept + `ProductVariants`, `OptionGroups`, `Options` (needed by the menu). |
| ProductRecipes / ProductRecipeItems | `Recipes` / `RecipeLines` (per variant). |
| InventoryItems / InventoryMovements / StockReceipts / StockReceiptItems / Suppliers | Kept (Items → Lines). |
| StockAdjustments | Merged into `InventoryMovements` + `StockCounts` for reconciliation. |
| Orders / OrderItems / OrderItemNotes | `Orders` / `OrderLines` (notes are a column; option selections in `OrderLineOptions`). |
| OrderDiscounts / OrderCharges / Payments / PaymentTransactions / Tables / OrderStatusHistory | Kept (`DiningTables`, + `TableZones`, `Refunds`, `CashSessions`, `CashMovements`). |
| KitchenTickets / Items / StatusHistory / PrintJobs / PrintJobAttempts | Kept. |
| DeliveryDrivers / DeliveryAssignments / DeliverySettlements | Kept (+ `DriverCommissionRules`). |
| ApplicationSettings / Workstations / PrinterConfigurations / AuditLogs / DatabaseBackupHistory | Kept (`BackupRecords`, + `RestoreRecords`, `SchemaInfo`, `NumberSequences`, `BinaryAssets`, `UserSessions`). |
| — | New: `Customers`, `PreparationMethods` (cooking/cleaning/marination, D-02), `ExpenseCategories`. |

## 13. Database deployment strategy (summary)

The full details are in [deployment](../deployment/installer-and-deployment.md).

1. SQL Server Express named instance **`FISHPOS`** on PC1:
   - static TCP port (default 1433, or 14330 if 1433 is taken);
   - TCP/IP enabled; Browser service not required;
   - mixed-mode auth;
   - `sa` disabled after provisioning.
2. Setup (`FishRestaurant.Setup`) does the following:
   1. creates the DB with `Arabic_100_CI_AI` and enables `READ_COMMITTED_SNAPSHOT` and `ALLOW_SNAPSHOT_ISOLATION`;
   2. applies EF migrations;
   3. creates the `app_rw` role with its DENY rules, and creates the `fishpos_app` login with a random 32-char password stored DPAPI-encrypted;
   4. seeds roles, permissions, workstations, settings, and the first manager.
3. Upgrades follow this order: verified backup → migrations in a transaction where possible → bump `SchemaInfo` → compatibility check on the clients.
4. Recovery model `SIMPLE`, plus frequent full backups. This is enough at this data volume (estimated < 2 GB/year, far below the 10 GB Express limit) and keeps maintenance simple for a non-technical owner. Upgrading to FULL with log backups is possible later if needed.
