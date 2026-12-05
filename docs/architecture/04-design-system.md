# 04 — UI/UX Design System

Status: **Draft, waiting for owner review**. Derived from the menu photos in `/menu`. Values are starting points that will be refined against a high-resolution logo (Q-C1).

## 1. Brand reading of the menu

| Element on the menu | Translates to |
|---------------------|---------------|
| Deep underwater blue background with light rays and bubbles | Dark navy app chrome and an ocean-blue primary colour |
| Gold/cream ribbon banners with dark navy Arabic headings (الوجبات، الشوربة…) | Section headers / category chips in gold with navy text |
| Navy content panels with white text and rounded corners | Product cards and panels: rounded 12 px, navy fill, white text |
| Wood planks, rope frame, ship wheel, anchor | Secondary accent (wood brown). Used **sparingly**, e.g. raw-fish "price of the day" panel framing. |
| Shark logo «سمكة قرش» with white outline and blue gradient | App header brand mark and receipt header (monochrome version) |
| Bold rounded Arabic display lettering | Display font for headings, plus a clean Arabic UI font for everything else |

## 2. Colour tokens

| Token | Hex | Use |
|-------|-----|-----|
| `Brand.Navy900` | `#08204A` | App background / shell header |
| `Brand.Navy700` | `#0E3470` | Panels, product cards |
| `Brand.Ocean500` | `#1667C7` | Primary buttons, selection |
| `Brand.Aqua300` | `#4FC3F7` | Focus ring, highlights, links |
| `Brand.Gold400` | `#F2C14E` | Category ribbons, totals emphasis, active tab underline |
| `Brand.Gold600` | `#D9A21B` | Gold hover / pressed |
| `Brand.Cream50` | `#FFF7E3` | Light surfaces (manager screens, receipt preview) |
| `Brand.Wood600` | `#7A4E2D` | Raw-fish "today's price" accent only |
| `Neutral.0/100/300/600/900` | `#FFFFFF` `#F2F5F9` `#C9D3E0` `#5B6B80` `#111827` | Text and surfaces on light screens |
| `Status.Available` | `#2E9E5B` | Table free |
| `Status.Occupied` | `#F2C14E` | Seated, nothing sent |
| `Status.Active` | `#1667C7` | Items sent to kitchen |
| `Status.WaitingPayment` | `#E4572E` | Bill printed / InstaPay pending |
| `Status.Danger` | `#D32F2F` | Errors, offline banner |
| `Status.Success` | `#2E7D32` | Confirmations |

Rules:
- Text on navy is white or gold. Text on gold is `Navy900`. All pairs are checked for ≥ 4.5:1 contrast.
- **Status is never shown by colour alone.** It always has colour + icon + label, because of colour-blind users and printouts.
- Two themes: **POS (dark, ocean)** for the cashier screens, which keeps the brand feel and reduces glare; **Back-office (light, cream/neutral)** for manager data screens, which are dense tables and easier to read light. Both share the same tokens and controls.

## 3. Typography

| Role | Font | Size (at 1080p) |
|------|------|------------------|
| Display (screen titles, brand) | **Lalezar** (OFL) — similar in weight and spirit to the menu headings | 28–36 |
| UI text | **Cairo** (OFL) — excellent Arabic + Latin, clear digits | 14–16 body, 18–20 POS item names |
| Numbers / totals | Cairo Bold, tabular figures | 22–40 (order total 40) |

- Western digits (A-12). Money format `1,250.00 ج.م` (configurable currency symbol). Weight format `1.250 كجم`.
- The fonts are embedded in the app (and used by the receipt renderer). They do not depend on what is installed in Windows.

## 4. Layout principles

- `FlowDirection=RightToLeft` at the root. Navigation sits on the right, the cart panel on the **left** in the POS (mirrored from LTR conventions), and numeric keypads keep the standard 7-8-9 layout.
- Minimum touch target 56×56 px; product cards 160×110 px (adapts by grid columns); a spacing scale of 4/8/12/16/24/32.
- Supported resolutions: 1366×768 (compact density) up to 1920×1080. Grids use `UniformGrid`/`WrapPanel` with adaptive columns, and there are no fixed-size windows.
- Keyboard: `F2` search product, `F4` weight entry, `F8` pay, `F9` send to kitchen, `Esc` back. The numeric keypad works directly in the weight and cash fields.

## 5. Screen blueprints

### Floor 1 POS

```
┌─────────────────────────────────────────────────────────────────────────┐
│ [شعار] سمكة قرش   | محطة الدور الأول | الكاشير: أحمد | وردية الخزينة: مفتوحة ● متصل │
├──────────────┬──────────────────────────────────────────────────────────┤
│  السلة (يسار)  │  [ أسماك خام ]  [ تيك أواي ]  [ دليفري ]   ← big tabs          │
│  بلطي 1.250كجم │  ┌ شريط الفئات (ذهبي) ───────────────────────────────┐   │
│   مشوي        │  │ أسماك | قشريات | ...                               │   │
│  ...          │  └─────────────────────────────────────────────────────┘   │
│ ───────────── │  ┌────────┐┌────────┐┌────────┐┌────────┐               │
│ الإجمالي       │  │ بلطي    ││ بوري   ││ دنيس   ││ جمبري  │  product cards│
│  1,250.00     │  │ 120/كجم ││ 200/كجم││ ...    ││ ...    │               │
│ [خصم][رسوم]   │  └────────┘└────────┘└────────┘└────────┘               │
│ [إرسال للمطبخ] │                                                          │
│ [دفع ▶]       │                                                          │
└──────────────┴──────────────────────────────────────────────────────────┘
```
- The Raw Fish tab uses the **wood/gold "سعر اليوم"** accent and shows price/kg large on each card. Tapping a card opens the weight keypad with the live total, then a preparation selector (none / تنظيف / تتبيل / cooking methods with fees).
- The Takeaway tab uses the ocean accent, with quantities, variants and options in a side sheet.

### Floor 2 POS: table map

```
┌─────────────────────────────────────────────────────────────────────────┐
│ header … | فلتر: الكل • متاحة • مشغولة • بانتظار الدفع | ⏳ InstaPay معلّق (2) │
├─────────────────────────────────────────────────────────────────────────┤
│ ┌─────────┐ ┌─────────┐ ┌─────────┐ ┌─────────┐                          │
│ │ طاولة 1 │ │ طاولة 2 │ │ طاولة 3 │ │ طاولة 4 │   each card:              │
│ │ ● متاحة │ │ ● نشطة  │ │ ● دفع   │ │ ● مشغولة│   number, status chip,    │
│ │         │ │ 850.00  │ │ 1,240.00│ │ محمد    │   total, customer, ⏱ 0:42 │
│ └─────────┘ └─────────┘ └─────────┘ └─────────┘                          │
└─────────────────────────────────────────────────────────────────────────┘
```
Tapping a table opens the order screen (the same composition as the Floor 1 takeaway screen, plus a "rounds" list showing what was sent, and «طباعة الفاتورة» (print bill) and «نقل/دمج» (move/merge) buttons).

### Manager area
A left (RTL: right) navigation rail with الرئيسية، الطلبات، المطبخ، المخزون، المنتجات والأسعار، الموظفين والحضور، الرواتب، الدليفري، التقارير، الإعدادات. Light theme, data grids with sticky filters, and KPI tiles that open the underlying list.

## 6. Reusable WPF building blocks
`BrandHeader`, `StatusChip`, `ProductCard`, `CategoryRibbon`, `TableCard`, `NumericKeypad` (qty / weight / cash modes), `MoneyText`, `QuantityText`, `CartPanel`, `TotalsPanel`, `ConfirmDialog`, `ManagerOverrideDialog`, `ReasonDialog`, `Toast`, `ConnectionBanner`, `BusyOverlay`, `KpiTile`, `DateRangeFilter`, `DataGridStyles`. They live in `Desktop/Controls` and `Desktop/Themes` (`Tokens.xaml`, `Pos.Theme.xaml`, `BackOffice.Theme.xaml`).

## 7. Assets needed from the owner
- Logo in high resolution (vector SVG/AI/PDF, or a PNG ≥ 1500 px) — the menu photo is not good enough. **Q-C1**
- A **monochrome (black on white)** logo variant for thermal receipts, or approval for us to derive one.
- Approval of the palette and fonts above, after seeing the Phase 1 shell.
