# 03 — Printing Strategy (receipts, bills, kitchen tickets)

Status: **Draft, waiting for owner review** · Decisions: D-01 (Arabic), D-04 (kitchen printer is USB on PC2) · ADR-004, ADR-009

## 1. Requirements recap

| Need | Source |
|------|--------|
| 3 thermal printers: Floor 1 receipt (PC1), Floor 2 receipt (PC2), Kitchen (USB on **PC2**). | Brief §9, D-04 |
| Floor 1 takeaway and raw-fish preparation tickets must reach the kitchen printer on PC2. | Brief §7 |
| Arabic text, logo, 58 mm and 80 mm paper. | D-01, brief §9 |
| A print failure is never silently treated as success. Retry, reprint and history are required. | Brief §7 |
| Printer names are not hardcoded. They are chosen from the Windows printers installed. | Brief rule 16 |

## 2. Architecture: durable queue + Station Agent

```mermaid
sequenceDiagram
  autonumber
  participant POS1 as Floor 1 POS (PC1)
  participant DB as SQL Server (PC1)
  participant AG2 as Station Agent (PC2, Windows service)
  participant SP as Windows spooler (PC2)
  participant KP as Kitchen printer (USB)
  POS1->>DB: BEGIN TRAN · insert Order + KitchenTicket + PrintJob(Kitchen, Queued) · COMMIT
  loop every 1 s
    AG2->>DB: claim Queued jobs for printers hosted on PC2 (UPDLOCK, READPAST)
  end
  AG2->>AG2: render PayloadJson → 1-bit raster (SkiaSharp + HarfBuzz)
  AG2->>SP: OpenPrinter / StartDocPrinter(RAW) / WritePrinter(ESC/POS bytes) / EndDocPrinter
  SP->>KP: bytes over USB
  AG2->>SP: poll job status until it leaves the queue without error (≤ 15 s)
  alt success
    AG2->>DB: PrintJob = Printed, attempt row (Succeeded)
  else error / offline / paper out / timeout
    AG2->>DB: attempt row (error) · AttemptCount++ · NextAttemptUtc = now + backoff · Queued (or Failed after N)
  end
  POS1->>DB: (poll) failed jobs / agent heartbeat → banner + reprint button
```

**Why a queue and an agent rather than printing straight from the app (ADR-004):**

1. **Floor 1 cannot reach a USB printer on PC2 directly.** The options were:
   - Windows printer sharing (`\\PC2\Kitchen`). This is fragile: it depends on SMB/credentials, it fails silently when PC2 sleeps, and the spooler on PC1 hides the errors.
   - A queue that PC2 itself drains. **Chosen.**
2. **Kitchen printing must work even when the Floor 2 POS app is closed or logged out.** A Windows service runs with no user logged in.
3. The queue lives in the same DB transaction as the order (outbox). Either the order and its ticket job both exist, or neither does. A print job is never lost.
4. History, retries, reprints and the "failed" state come for free from the job table.
5. **The same path serves all printers**, including the local receipt printers, so everything has one behaviour and one set of logs.
   - Latency is about 1 s of polling plus render time. That is fine for receipts.
   - Optional optimisation: the Desktop app on the same machine can wake the local agent through a named pipe, so local receipts print instantly.

### Agent responsibilities
- Read its local `station.json`, then the `WorkstationId` and the printers hosted by that workstation.
- Every 10 s, write a heartbeat (`Workstations.AgentHeartbeatUtc`, version) and the status of each printer (spooler status: offline, paper-out, error where the driver reports it).
- Claim jobs → render → send → confirm → record the attempt. Retry with backoff of 5 s, 15 s, 30 s, 60 s, then every 2 min, up to **N = 10 attempts or 15 minutes** (configurable). After that the job becomes `Failed` and needs a human to reprint or cancel it.
- Recover stale claims (status `Printing` older than 2 minutes) after a crash.
- **Kitchen jobs older than X minutes (default 20) are not auto-retried.** They are marked `Failed` so that a stale ticket doesn't print surprisingly late. A human decides.
- On PC1 only, run the backup scheduler (see the deployment document).

### Is it really printed?
On Windows, "the spooler accepted the bytes" is not the same as "paper came out". The agent does the following:
- watches the spooler job until it completes or errors, using `GetJob` / the job status flags (`JOB_STATUS_ERROR`, `PAPEROUT`, `OFFLINE`, `PRINTED`, `DELETED`);
- checks the printer status before sending: if it is offline or in error, it does not send and fails fast;
- treats a job still sitting in the spooler after 15 s as a **failure**, removes it from the spooler and retries. This prevents a burst of old tickets printing at once when the printer comes back.

USB thermal printers with Windows drivers usually report offline and paper-out through the spooler. Some cheap models don't. Mitigations:
- ESC/POS real-time status (`DLE EOT`) cannot be read back through the spooler, so it is not used.
- **Test with the owner's actual models in Phase 4** (Q-B5).
- There is a «إعادة طباعة» (reprint) button on every order and every ticket.

## 3. Rendering: why raster

ESC/POS text mode relies on printer code pages. Most thermal printers sold in Egypt either have no Arabic code page, or print isolated letters without shaping (glyphs not joined), and they print left-to-right. That is not acceptable for receipts.

**Decision (ADR-009):** render every document to a monochrome bitmap and send it as an ESC/POS raster image (`GS v 0`), followed by feed and cut (`GS V`).

| Step | Detail |
|------|--------|
| Document model | `ReceiptDocument` / `KitchenTicketDocument` / `CashSessionReportDocument`. These are plain C# records serialized to `PrintJobs.PayloadJson`. |
| Layout | A small layout engine draws rows (text, two-column, table, separator, image, QR later). It handles RTL and wraps long Arabic names. |
| Text shaping | SkiaSharp + **HarfBuzzSharp** (`SKShaper`) give correct Arabic joining and bidi for mixed Arabic and numbers. |
| Fonts | Cairo (Bold for headers, SemiBold for items), embedded with the app (OFL licence). Kitchen tickets use larger type (item lines ~28 px high) so they are readable at arm's length. |
| Width | 58 mm → 384 dots, 80 mm → 576 dots (203 dpi). Can be overridden per printer (some 80 mm heads are 512 dots). |
| Dithering | The logo is pre-converted to 1-bit with Floyd–Steinberg once, when it is uploaded, and the result is cached. Text is thresholded, not dithered. |
| Output | `GS v 0` raster in bands of at most 255 lines (some printers have small buffers), then `ESC d n` feed, then `GS V 66 0` partial cut if `AutoCut`. `ESC p` drawer kick if `OpenDrawerOnCash` and the payment includes cash. |
| Fallback mode | `WindowsDriver`: print the same bitmap through `System.Drawing.Printing` / GDI for printers that reject raw ESC/POS. Cutting and the drawer then depend on the driver settings. |
| Testability | The renderer outputs a PNG in unit tests (golden-image snapshot tests for receipts and tickets, 58 and 80 mm). |

Rendering happens **in the agent**, not the POS. That keeps the POS fast, and a reprint renders from the same stored payload.

## 4. Routing rules

```mermaid
flowchart TD
  A[Order event] --> B{Event}
  B -->|Send to kitchen round N| C{Any lines with RequiresKitchen\nor kitchen preparation?}
  C -->|no| Z[No kitchen ticket]
  C -->|yes| D[KitchenTicket New/Additional\n+ PrintJob role=Kitchen]
  B -->|Void sent line| E[KitchenTicket Void\n+ PrintJob role=Kitchen]
  B -->|Pre-bill| F[PrintJob role=station receipt printer, PreBill]
  B -->|Payment completed| G[PrintJob role=station receipt printer, Receipt]
  B -->|Cash session close| H[PrintJob CashSessionReport on station printer]
  D & E & F & G & H --> R{Printer role has\nRedirectToPrinterId?}
  R -->|yes| S[Use redirect target]
  R -->|no| T[Use configured printer]
```

| Order source | Kitchen ticket? | Header |
|--------------|-----------------|--------|
| DineIn (Floor 2) | Yes, for lines with `RequiresKitchen` (drinks can be configured as no-kitchen) | `داخلي – طاولة 4 – جولة 2` |
| Takeaway (Floor 1) | Yes, for `RequiresKitchen` lines | `تيك أواي – #1025` |
| Delivery (Floor 1) | Yes | `دليفري – #1030` |
| RawFish with cleaning/marination/cooking flagged `RequiresKitchen` | Yes, only those lines | `تجهيز سمك – #1026` + the method (e.g. «مشوي») |
| RawFish without preparation | **No** | — |

"Station receipt printer" = the role that matches the workstation where the action happened: Floor 1 → `Floor1Receipt`, Floor 2 → `Floor2Receipt`. If a manager reprints from PC1 a receipt for a Floor 2 order, they choose which printer to use. The default is their own station's printer.

## 5. Document contents

**Kitchen ticket (80 mm suggested):**
```
==============================
     تيك أواي – #1025
     جولة 1   |   جديد
==============================
 الوقت: 14:32      الكاشير: أحمد
------------------------------
 2  ×  طاجن جمبري ريد صوص
 1  ×  أرز سي فود
       ملاحظة: بدون شطة
 1.250 كجم  بلطي  ← مشوي
------------------------------
 عدد الأصناف: 4
==============================
```
- Additional round: «إضافة – جولة 2» in inverted (white-on-black) style, so the kitchen notices it.
- Void ticket: «إلغاء» banner with a strikethrough on the items and the reason.
- No prices on kitchen tickets.

**Customer receipt:** logo; name; address and phones; receipt no, order no and type; table; customer name and phone; cashier; date and time; lines (name / qty or weight / price / total); subtotal; discounts; charges (cooking, delivery); total in large type; payment method and status; tendered and change; footer («البحر في طبقك... والطعم في قلبك» by default); «نسخة» banner on reprints.

**Pre-bill:** the same as the receipt, but with «فاتورة مبدئية – غير مدفوعة» and no payment block.

## 6. Configuration and setup UX

- *Settings → Printers* (manager) lists the 3 roles. For each role, the manager:
  - picks the host workstation, then a printer from that host's installed printers (each agent publishes its local printer list to `Workstations` at startup);
  - sets paper width, mode, cut, drawer and copies;
  - can press **Test print**.

  This lets the manager configure PC2's kitchen printer from PC1 (brief: "configure remote printers centrally").
- A test print goes through the real queue and shows a live result: *Queued → Printing → Printed / Failed (reason)*.
- During installation, the Setup wizard on each PC pre-selects only that PC's printers and runs a test print.

## 7. Failure handling summary

| Failure | What the user sees | Recovery |
|---------|--------------------|----------|
| Printer offline / paper out | Red badge on the order and ticket, plus a banner «فشل الطباعة على طابعة المطبخ» (printing to the kitchen printer failed) | Automatic retry. Press «إعادة المحاولة» (retry) after fixing. |
| PC2 agent down / PC2 off | Banner «طابعة المطبخ غير متصلة – جهاز الدور الثاني لا يستجيب» (kitchen printer offline — the Floor 2 PC is not responding) on all stations | Start PC2, or the manager redirects the Kitchen role to the Floor 1 printer. |
| Job failed permanently | It stays in the «طباعات فاشلة» (failed prints) list until it is reprinted or cancelled with a reason | Reprint creates a new job (`IsCopy` = false for the first successful print of a kitchen ticket). |
| Rendering bug / bad payload | Failed with an error code; the log has the details | A developer fixes it. The payload is kept, so a reprint works after the fix. |

## 8. Open items
- Q-B5: printer models (paper width, dots per line, cutter, drawer). Some printers need `GS v 0` in chunks or need `ESC @` initialisation. Handled per model in Phase 4 testing.
- Q-B6: do they need a cash drawer on Floor 1 and/or Floor 2?
- Later: a QR code on the receipt (for example for an InstaPay link or an e-receipt), if ETA e-receipt becomes required (Q-A1).
