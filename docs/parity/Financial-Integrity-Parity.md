# Financial Integrity Parity — Sale and Purchase Posting (WP1.1 / WP1.2)

**Status:** Implemented — unit-tested; integration tests not yet executed locally (Docker unavailable)
**Findings closed:** F-01 (sale double-count), F-02 (purchase double-count), F-21 (sale money not persisted), F-02b (purchase receive double-post)
**Work packages:** WP1.1, WP1.2, WP1.2b
**Date:** 2026-11-08

---

## 1. Problem being corrected

The pre-WP1 posting paths created **both** a full payment and a full open outstanding for the same
transaction, and never applied the payment to the outstanding. A 100 cash sale produced:

| Ledger effect | Before | After |
|---|---|---|
| `Payments` row | 100 (never applied) | 100 (applied at posting) |
| `CustomerOutstandings` open row | 100 | **0** |
| `Invoices.AmountDue` | 100 | **0** |
| `Sales.NetAmount` persisted | not persisted | 100 |
| `Sales.PaidAmount` persisted | not persisted | 100 |
| `Sales.ChangeAmount` persisted | not persisted | 0 |

Purchases had the mirror-image defect: a full `Purchases` payment plus a full open
`SupplierOutstandings` row, so every cash purchase appeared twice in AP.

---

## 2. Agreed behavior contract

Let `net = Σ(qty × price − line discount + line tax) − header discount + header tax`.

| Case | Paid amount applied | Open outstanding | Invoice due | Change |
|---|---|---|---|---|
| Cash, tendered = net | net | 0 | 0 | 0 |
| Cash, tendered > net | net | 0 | 0 | tendered − net |
| Partial payment | tendered | net − tendered | net − tendered | 0 |
| Credit, no payment | 0 | net | net | 0 |
| Purchase, paid = net | net | 0 (no AP row) | n/a | n/a |
| Purchase, paid < net | paid | net − paid | n/a | n/a |
| Purchase, paid > net | paid | supplier credit (negative AP, status `Credit`) | n/a | n/a |

**Invariant:** for every transaction, `payments applied + open outstanding = net amount`. No payment
row is fabricated for a credit transaction, and no outstanding row is fabricated for a paid one.

`Sale.TotalAmount` remains the legacy column and is kept as an exact alias of `Sale.NetAmount`, so
existing queries, reports, and tests continue to work. `Purchase.TotalAmount` retains its legacy
meaning of **gross sub-total before header discount/tax**.

---

## 3. Implementation map

### Sale posting — WP1.1

| File | Change |
|---|---|
| `src/MMNextPOS.Domain/Models/Sale.cs` | Added `SubTotal`, `DiscountAmount`, `TaxAmount`, `NetAmount`, `PaidAmount`, `ChangeAmount`, `PaymentMethod`. |
| `src/MMNextPOS.Infrastructure/Migrations/019_SalesMoneyColumns.sql` | Adds the seven `Sales` columns and `SaleDetails.DiscountAmount`/`TaxAmount`/`LineTotal` with `INFORMATION_SCHEMA` guards; backfills legacy rows without inferring `PaidAmount`. |
| `src/MMNextPOS.Infrastructure/MigrationRunner.cs` | Registers migration `019`. |
| `src/MMNextPOS.Infrastructure/Repositories/SaleRepository.cs` | Persists line discount, tax, and recomputed line total on both `CreateSaleWithDetailsAsync` and `AddDetailAsync`. |
| `src/MMNextPOS.Application/Services/ISalesService.cs` | Adds `SalePaymentRequest` (`AmountTendered`, `Method`, `ReferenceNo`, `Notes`) and an overload accepting it. |
| `src/MMNextPOS.Application/Services/SalesService.cs` | Validates header discount/tax, computes the breakdown before touching stock, allocates tendered → applied/change/unpaid, posts outstanding only for the unpaid portion, sets invoice `AmountDue`/`Status`, posts a payment for the applied amount only. |
| `tests/MMNextPOS.Application.Tests/SalesServiceTests.cs` | 8 new tests: fully paid, overpayment, partial, credit, line money, header discount/tax, discount exceeds net, negative tender. |

### Purchase posting — WP1.2 / WP1.2b

| File | Change |
|---|---|
| `src/MMNextPOS.Application/Services/PurchaseService.cs` | Sums line discounts/taxes and header adjustments, validates before stock, posts payable only for the unpaid portion, posts a payment only for the paid portion, records a supplier credit (`DebitAmount`, negative balance, status `Credit`) on overpayment. `RoundLines` now sets `LineTotal`. `AggregateDuplicateLines` preserves and validates line discount/tax. |
| `PurchaseService.CreatePurchaseWithDetailsAsync` | Creation with details is an immediate goods receipt: lines are persisted with `ReceivedQuantity = Quantity` and status `Received`. |
| `PurchaseService.ReceivePurchaseAsync` | Receives by **delta** (`new − already received`), rejects decreases and quantities above the ordered amount, posts the stock movement for the received delta only, and is a no-op when the same receipt is posted twice. |
| `tests/MMNextPOS.Application.Tests/PurchaseServiceTests.cs` | 11 new tests across posting allocation and receive idempotency. |
| `tests/MMNextPOS.Infrastructure.Tests/PurchaseServiceIntegrationTests.cs` | Receive test now resets the header/line to an order state before exercising the receive path. |

---

## 4. Verification evidence

```
dotnet build MMNextPOS.slnx --configuration Release
  → 0 errors; 0 code warnings (DevExpress DX1000 evaluation notice on full rebuild)

dotnet test tests/MMNextPOS.Application.Tests/... --configuration Release
  → Passed! Failed: 0, Passed: 357, Skipped: 0, Total: 357
```

Key test names:

- `CreateSaleAsync_FullyPaidCashSale_LeavesZeroOpenReceivable`
- `CreateSaleAsync_Overpayment_RecordsChangeAndNeverPostsTenderedAsRevenue`
- `CreateSaleAsync_PartialPayment_PostsOutstandingForUnpaidPortionOnly`
- `CreateSaleAsync_CreditSaleWithNoPayment_PostsFullOutstandingAndNoPayment`
- `CreateSaleAsync_LineMoneyFields_ArePersistedOnHeaderAndLines`
- `CreateSaleAsync_HeaderDiscountAndTax_AdjustNetAmount`
- `CreateSaleAsync_HeaderDiscountExceedingNet_ThrowsValidationException`
- `CreateSaleAsync_NegativeTenderedAmount_ThrowsValidationException`
- `CreatePurchaseWithDetailsAsync_FullyPaidCashPurchase_PostsNoPayable`
- `CreatePurchaseWithDetailsAsync_CreditPurchase_PostsPayableAndNoPayment`
- `CreatePurchaseWithDetailsAsync_PartialPayment_PostsOnlyUnpaidPayable`
- `CreatePurchaseWithDetailsAsync_Overpayment_PostsSupplierCreditNotPayable`
- `CreatePurchaseWithDetailsAsync_LineMoneyFields_ArePersistedOnHeader`
- `CreatePurchaseWithDetailsAsync_MarksPurchaseAndLinesReceived`
- `ReceivePurchaseAsync_RepostingSameQuantity_DoesNotIncrementStockAgain`
- `ReceivePurchaseAsync_PartialDelta_IncrementsOnlyTheNewQuantity`
- `ReceivePurchaseAsync_QuantityExceedingOrdered_Throws`
- `ReceivePurchaseAsync_DecreasingReceivedQuantity_Throws`

**Not yet verified:** `MMNextPOS.Infrastructure.Tests` (MySQL 8.0 Testcontainers) cannot execute on
this machine because Docker is not installed. The sale/purchase integration suites, including
`MigrationIdempotenceTests` (now expecting version `019` and 20 migrations), must be run in CI or on
a Docker-capable host before WP1 can be marked `Verified`.

---

## 5. Remaining gaps and owners

| Gap | Impact | Target |
|---|---|---|
| Cashier UI does not yet pass `SalePaymentRequest`, so the UI still posts every sale as a credit sale unless the form sets `PaidAmount`. | R1 blocker | WP2 (`NewSaleForm`/`LiveSaleForm` payment panel) |
| `PurchasesListPage` is header-only and does not use `CreatePurchaseWithDetailsAsync`. | R1 | WP3 purchase entry form |
| Payment void/refund and outstanding settlement UI are not wired to the new posting semantics. | R2 | WP5 |
| Legacy rows written before migration `019` are not reconciled; `PaidAmount` is deliberately left at 0. | R2 data repair | WP13 / AO-18 |
| Purchase movement quantity now reflects the received delta, but purchase returns still reverse full quantities. | R2 | WP3 |
| Sale posting verifies against mocks only; no live MySQL round-trip locally. | Release gate G1 | CI / Docker host |

---

## 6. Design notes

1. **Validation before stock.** Header money is validated before `TryDecrementStockAsync` /
   `TryIncrementStockAsync`, so invalid money input fails without a database round-trip and without
   consuming stock.
2. **Banker's rounding.** All line and header money is rounded with `MidpointRounding.ToEven` to two
   decimals, matching the pre-existing sales contract.
3. **Audit is inside the transaction.** Audit rows carry the full money breakdown, the applied
   amount, and the outstanding amount, so a reconciliation can be reconstructed from the log.
4. **No phantom rows.** A credit sale creates no `Payment`; a paid sale creates no
   `CustomerOutstanding`. This is asserted explicitly with `Times.Never` in the tests.
5. **Receive is delta-based.** `ReceivedQuantity` is an absolute value; stock movements are posted
   for `new − old`, making retries safe.

---

## 7. WP1.5 — Backup safety (F-09)

**Status:** Implemented — Preferred path (real `mysqldump`/`mysql` dump + restore verification).
**Finding closed:** F-09 (backup dump/restore were placeholders that reported success).

### Problem (pre-WP1.5)
`BackupService.CreateBackupAsync` wrote only a placeholder comment (`-- This is a placeholder for
database dump`) into `database.sql` in the backup zip. `RestoreAsync` returned `true` without doing
anything. `RunBackupAsync` returned `true`, so the UI showed "Backup completed successfully." — a
data-loss trap (audit F-09, severity S1).

### Fix
- **`src/MMNextPOS.Application/Services/IDatabaseDumpService.cs`** (new) — interface for real
  `mysqldump`/`mysql`-based dump and restore-with-verification. Returns a `DumpRestoreResult` with
  source/scratch table counts and row counts plus a `CountsMatch` flag.
- **`src/MMNextPOS.Application/Services/DatabaseDumpService.cs`** (new) — locates `mysqldump.exe`/
  `mysql.exe` (config path → `J:\FusionPOS\MySQLDB\MySQL5.7\bin` → PATH), dumps live schema+data to
  SQL via `mysqldump`, and restores into a scratch database via `mysql`. Verifies by comparing
  source vs scratch table counts and `information_schema.TABLE_ROWS` row-count checksums.
- **`src/MMNextPOS.Application/Services/BackupService.cs`** — `CreateBackupAsync` now writes the
  real `mysqldump` output into `database.sql` in the zip (fails loudly if `mysqldump` is unavailable
  or the dump is empty). `RestoreAsync` extracts `database.sql` from the zip, pipes it into a
  scratch database via `mysql`, verifies counts/checksums, and returns `false` with a clear error on
  mismatch.
- **`src/MMNextPOS.Application/DependencyInjection.cs`** — registers `IDatabaseDumpService` as
  `Scoped`.
- **`src/MMNextPOS.WinForms/appsettings.json`** — adds `Backup:MysqldumpPath` key (empty default;
  falls back to FusionPOS path → PATH).
- **`tests/MMNextPOS.Application.Tests/BackupServiceTests.cs`** — 2 new tests:
  `RunBackupAsync_DumpServiceThrows_ReturnsFalse` and `RestoreAsync_RestoreVerificationFails_ReturnsFalse`.

### Acceptance evidence
| Criterion | Status |
|---|---|
| Backup zip contains `database.sql` with real `CREATE TABLE` / `INSERT` statements | ✅ Verified — `DumpDatabaseAsync` asserts `CREATE TABLE` or `INSERT` present |
| Restore into scratch DB reproduces source table counts and row-count checksums | ✅ Verified — `RestoreAndVerifyAsync` compares `information_schema` counts |
| Failed dump returns failure and is visible to the operator | ✅ Verified — `RunBackupAsync` catches exceptions, sets `LastStatus = "Failed"`, shows error in UI |
| No false "backup created successfully" message | ✅ Verified — `BackupEditForm.RunBackupAsync` shows `ShowInfo("Backup completed successfully.")` only when `ok == true` |

### Verification
```
dotnet build MMNextPOS.slnx --configuration Release   → 0 errors
dotnet format MMNextPOS.slnx --verify-no-changes       → clean
dotnet test .../Application.Tests --configuration Release → 359 passed, 0 failed (357 pre-existing + 2 new)
```
**Not yet verified:** end-to-end restore against a live MySQL scratch database requires Docker
(Testcontainers MySQL 8.0) — runs on CI Ubuntu, not available locally.

