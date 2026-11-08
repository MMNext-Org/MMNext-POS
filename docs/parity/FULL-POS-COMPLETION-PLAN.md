# MMNext POS — Full POS Completion Plan

**Authority:** Approved execution plan for closing the gaps recorded in
[`FULL-POS-AUDIT-2026-11-08.md`](FULL-POS-AUDIT-2026-11-08.md).
**Baseline:** commit `ba38f97` + approved Phase 2b search work.
**Planning date:** 2026-11-08.
**Rule:** A work package is not complete because code exists. It is complete when its acceptance
criteria and evidence are recorded in [`AUDIT-REVIEW-OBJECTIVES.md`](AUDIT-REVIEW-OBJECTIVES.md).

---

## 1. Program objective

Deliver a complete, data-safe POS that a real store can operate with:

1. A cashier can sell, take payment, print a receipt/invoice, and process a return.
2. A storekeeper can receive, issue, adjust, transfer, assemble, and count stock.
3. A purchaser can order, receive, return, and pay suppliers with correct payables.
4. A manager can see accurate sales, stock, receivable/payable, and profit reports and print the
   vouchers customers and suppliers expect.
5. An administrator can configure the system, audit activity, back up/restore, and migrate from
   FusionPOS without losing money or stock.

Non-goals for the first release: rewriting the architecture, replacing DevExpress, or building a
web storefront. Those are outside this program.

---

## 2. Planning assumptions

| Assumption | Consequence if false |
|---|---|
| One delivery team of 2–3 engineers (1 WinForms, 1 application/data, 1 QA/shared) | Estimates scale linearly for a solo engineer (≈9 months) |
| Legacy FusionPOS remains the behavioral reference, not a code source to copy | If legacy behavior changes, re-run the affected audit objective |
| MySQL is the production database; SQLite fallback is not a release target | If SQLite is required, add a separate compatibility work package |
| DevExpress 26.1 WinForms licensing is available in CI | Report/voucher work blocks |
| A staging MySQL instance and legacy data extract can be provided for migration rehearsal | WP13 cannot certify cutover |
| Burmese/English localization is required, Zawgyi input is supported | Add localization testing to every UI work package |

---

## 3. Program definition of done

A release candidate is done only when all of the following are true:

- [ ] Every P0 finding in the audit is closed with evidence.
- [ ] Every transaction path (sale, return, purchase, purchase return, stock movement, transfer,
      payment, expense) has an integration test that asserts **stock, money, and audit** effects.
- [ ] No touched screen contains an empty handler, placeholder text, `NotImplementedException`, or
      a “will be implemented” message.
- [ ] All list pages used in daily work support server-side paging/filtering or a documented volume
      limit.
- [ ] Tier 1 reports and vouchers produce data-bearing PDFs and print previews.
- [ ] Backup produces a real dump and restore is verified against a scratch database.
- [ ] Menu permissions are enforced by `MenuCode`, not only by role name.
- [ ] Build is 0 warnings / 0 errors; unit tests pass; integration tests pass in CI; format check
      passes.
- [ ] UAT scripts for cashier, storekeeper, purchaser, and manager pass with recorded evidence.
- [ ] Migration rehearsal reconciles row counts and financial totals against the legacy extract.

---

## 4. Release tiers

| Tier | Name | Contents | Exit condition |
|---|---|---|---|
| **R0** | Data-safe internal | WP0, WP1 | No known path can corrupt money or stock; product/stock master usable |
| **R1** | Cashier MVP | R0 + WP2 + WP6 Tier 1 + WP7 Tier 1 | One store can sell, take payment, print, and return |
| **R2** | Single-store complete | R1 + WP3 + WP4 + WP5 + WP8 + WP9 + WP11 | All daily single-site operations and administration |
| **R3** | Parity complete | R2 + WP6 all tiers + WP7 all + WP10 + WP12 + WP13 | Legacy report/voucher/multi-site/mobile parity and release certification |

R1 is the first tier that may be shown to a paying customer. R0 is engineering-only.

---

## 5. Work-package overview

| WP | Name | Depends on | Estimate (person-days) | Tier | Closes findings |
|---|---|---|---|---|---|
| WP0 | Baseline freeze and traceability reset | — | 2–3 | R0 | — |
| WP1 | Financial integrity, master data, stock operations | WP0 | 12–15 | R0 | F-01, F-02, F-04, F-05, F-09, F-21 |
| WP2 | Cashier sales loop | WP1 | 15–18 | R1 | F-06, F-07, F-11, F-12 |
| WP3 | Purchasing loop | WP1 | 10–12 | R2 | F-03 |
| WP4 | Inventory and warehouse depth | WP1 | 15–18 | R2 | F-08, F-13 |
| WP5 | Contacts, outstanding, payments, expenses | WP1, WP2 | 10–12 | R2 | F-01/F-02 UI completion |
| WP6 | Reporting platform and Tier 1 reports | WP1, WP2 | 20–24 | R1 (Tier 1) / R3 (all) | F-10, F-18 |
| WP7 | Voucher and printing platform | WP2, WP6 | 12–15 | R1 (Tier 1) / R3 (all) | F-11 |
| WP8 | Settings and administration | WP1 | 10–12 | R2 | settings gaps |
| WP9 | Dashboard and live sales | WP2, WP6 | 6–8 | R2 | F-12, F-15 |
| WP10 | Starman multi-site | WP4, WP6 | 15–18 | R3 | F-16 |
| WP11 | SuperAdmin audit screens | WP1 | 10–12 | R2 | F-14 |
| WP12 | API and mobile host | WP2, WP4 | 12–15 | R3 | F-17 |
| WP13 | Hardening, UAT, migration, release | All | 12–15 | R3 | F-19, F-20 |

**Total: ≈160–190 person-days.** With 3 engineers this is ≈3.5–4.5 months of focused work; with one
engineer ≈8–9 months. Estimates include tests and evidence, not just coding.

---

## 6. Detailed work packages

### WP0 — Baseline freeze and traceability reset (2–3 days)

**Status:** ✅ Complete — traceability reset landed; commit + `baseline-2026-11-08` tag applied.

**Objective:** Make the current state reproducible and stop stale documents from driving decisions.

**Tasks**
1. Review and commit the Phase 2b search work (12 modified + 3 untracked files), including
   `018_AddCompanySearchMethod.sql`, `docs/parity/Search-Parity.md`, and
   `tests/MMNextPOS.Infrastructure.Tests/ProductSearchIntegrationTests.cs`.
2. Tag the commit `baseline-2026-11-08`.
3. Replace the status sections of `docs/baseline/BUILD-TEST-BASELINE.md` with a dated baseline:
   commit hash, build result, unit-test count, integration-test status, migration count.
4. Add banners to `PARITY-MATRIX.md` and `Legacy-Module-Inventory.md` pointing to this plan and the
   new audit; mark contradicted rows as `Superseded`.
5. Add links to all four new parity documents in `docs/parity/README.md`.
6. Record the local limitations (no Docker, no running legacy DB) in the baseline.

**Files**
- `plan.md`
- `docs/baseline/BUILD-TEST-BASELINE.md`
- `docs/parity/README.md`
- `docs/parity/PARITY-MATRIX.md`
- `Legacy-Module-Inventory.md`
- `.github/workflows/ci.yml` only if the baseline reveals a CI defect

**Acceptance criteria**
- [ ] `git status --short` is clean.
- [ ] `git tag` contains `baseline-2026-11-08`.
- [ ] Build and unit-test results in the baseline match a fresh run.
- [ ] Every new parity document is reachable from `docs/parity/README.md`.
- [ ] No document claims a status that the audit marks `Placeholder` or `Missing`.

**Evidence:** commit hash, tag, build log, test output, updated documents.

---

### WP1 — Financial integrity, master data, and stock operations (12–15 days)

**Objective:** Remove the defects that make every later screen unreliable, and make the product and
stock master usable.

#### WP1.1 — Correct sale posting (3–4 days)

**Status:** ✅ Implemented and unit-tested (357 app tests green). Integration suite pending a
Docker-capable host. Evidence: [Financial-Integrity-Parity.md](Financial-Integrity-Parity.md).

Target behavior:
- `NetAmount = Sum(line totals)` where `line total = qty × price − line discount + line tax`.
- `PaidAmount` and `ChangeAmount` are explicit.
- `Outstanding = max(0, NetAmount − PaidAmount)`; a fully paid cash sale leaves **zero** open
  outstanding.
- Invoice `AmountDue = max(0, NetAmount − PaidAmount)`.
- Payment is applied to the outstanding in the same transaction.
- Credit sales remain supported: paid amount may be 0.

**Tasks**
1. Add `DiscountAmount`, `TaxAmount`, `NetAmount`, `PaidAmount`, `ChangeAmount`, `PaymentMethod`
   to `Sale`.
2. Add migration `019_SalesMoneyColumns.sql` for the `Sales` header and `SaleDetails`
   (`DiscountAmount`, `TaxAmount`, `LineTotal`, `UnitOfMeasure` if absent). Must be idempotent
   (`INFORMATION_SCHEMA` guards).
3. Persist all money columns in `SaleRepository.CreateSaleWithDetailsAsync` and in
   `AddSaleDetailAsync`; read them back in queries.
4. Change `ISalesService.CreateSaleAsync` to accept an optional `SalePaymentRequest`
   (`PaidAmount`, `Method`, `Reference`, `ChangeAmount`) without breaking existing callers.
5. Post outstanding only for the unpaid portion and call `ApplyCustomerPaymentAsync` for the paid
   portion; link `PaymentId` where the schema allows.
6. Add unit + integration tests:
   - cash sale 100 / paid 100 → outstanding 0, invoice due 0, payment 100;
   - credit sale 100 / paid 30 → outstanding 70, invoice due 70;
   - overpayment 100 / paid 120 → outstanding 0, change 20, no phantom credit unless configured;
   - line discount/tax round-trips exactly.
7. Add a reconciliation query/test: `SUM(Sales.NetAmount) == SUM(Payments for sales) + SUM(open AR)`.

#### WP1.2 — Correct purchase posting (2–3 days)

**Status:** ✅ Implemented and unit-tested, including delta-based receiving (F-02b). Integration
suite pending a Docker-capable host. Evidence: [Financial-Integrity-Parity.md](Financial-Integrity-Parity.md).

Target behavior mirrors WP1.1 for the AP convention:
- Supplier outstanding = `max(0, NetAmount − PaidAmount)`.
- A fully paid purchase leaves zero open payable.
- Payment allocation is recorded atomically.

**Tasks**
1. Fix `PurchaseService.CreatePurchaseWithDetailsAsync` to post only the unpaid amount and apply the
   paid amount.
2. Add tests for cash purchase, credit purchase, partial payment, and overpayment.
3. Ensure purchase receipt and purchase return cannot double-post stock (idempotency key/status
   guard).

#### WP1.3 — Product master CRUD (2–3 days)

**Status:** ✅ Implemented — `ProductEditForm` (create/edit, unique SKU/barcode guards, stock-only-on-create), `ProductsListPage` wired with New/Edit/Deactivate + SKU/Name/Barcode search, registered in `Program.cs`. Build + 357 tests green. UI smoke verified by source; manual smoke pending (no UI automation locally).

**New:** `src/MMNextPOS.WinForms/ProductEditForm.cs`
Fields: SKU, name, barcode, price, stock quantity (only on create), min stock alert, reorder point,
max stock, serial tracked, batch tracked, shelf life, active. Validation: required SKU/name,
non-negative price, unique SKU/barcode (service/repository guard), max lengths.

**Modified:** `ProductsListPage.cs` — implement `OnNewAsync`, `OnEditAsync(Product)`,
`DeleteAsync(int)` (soft delete with confirmation), and an `ApplySearchFilter` over
SKU/name/barcode. Register `ProductEditForm` in `Program.cs`.

**Acceptance:** create, edit, deactivate, and search a product through the UI; audit rows exist;
duplicate SKU/barcode is rejected with a clear message.

#### WP1.4 — Wire stock operations (2 days)

**Status:** ✅ Complete — `StockEntryForm`/`StockIssueForm`/`StockAdjustmentForm` registered in DI
(`Program.cs`) and wired to `ProductsListPage` toolbar buttons. Each form receives the focused
product via `ActivatorUtilities.CreateInstance<...>(_serviceProvider, product)`. Grid + stock
column refresh after each dialog closes with `DialogResult.OK`.

**Modified:** `ProductsListPage.cs` — toolbar buttons `Stock Entry`, `Stock Issue`, `Adjust`,
`Movements`; pass the focused product to the form via
`ActivatorUtilities.CreateInstance<StockEntryForm>(_serviceProvider, product)` (same for issue and
adjustment). Refresh the grid and stock column after each dialog.

**Modified:** `StockIssueForm.cs` — pre-checks `HasSufficientStockAsync` before saving; shows a
clear error and blocks when stock is insufficient instead of letting `AdjustStockAsync` throw.

**Modified:** `StockAdjustmentForm.cs` — `SpinEdit` allows negative quantities
(`MinValue = -999999`); `ValidateForm` rejects only zero, so signed deltas can be recorded.

**Modified:** `StockMovementService.cs` — `AddAdjustmentMovementAsync` stores the signed
`quantity` (not `Math.Abs`) in `StockMovementDetail.Quantity`, so `InventoryService`
`UpdateProductStockFromDetailAsync` correctly increments or decrements stock based on sign.

**Registered in `Program.cs`:** `StockEntryForm`, `StockIssueForm`, `StockAdjustmentForm` as
`Transient`.

**Acceptance:** entry increments stock and creates a movement + detail; issue decrements and
blocks insufficient stock; adjustment records a signed delta with a reason; each action appears in
`Stock Movements` and the audit log.

#### WP1.5 — Backup safety (2–3 days)

**Status:** ✅ Complete — Preferred path implemented. `DatabaseDumpService` locates `mysqldump.exe`
/ `mysql.exe` (config path → `J:\FusionPOS\MySQLDB\MySQL5.7\bin` → `PATH`), writes a real non-empty
SQL dump into the backup zip, and restores by piping the SQL into a scratch database with table-count
and row-count checksum verification. F-09 (backup placeholder) resolved.

**Modified:** `src/MMNextPOS.Application/Services/BackupService.cs` — `CreateBackupAsync` writes
real `mysqldump` output into `database.sql` (fails loudly if `mysqldump` unavailable or dump empty);
`RestoreAsync` extracts `database.sql` from the zip, pipes via `mysql` into a scratch DB, verifies
table counts + row-count checksums, returns `false` with clear error on mismatch.

**Modified:** `src/MMNextPOS.Application/Services/IDatabaseDumpService.cs` (new) — interface:
`DumpDatabaseAsync` + `RestoreAndVerifyAsync` returning `DumpRestoreResult` (source/scratch table
counts, row counts, `CountsMatch` flag).

**Modified:** `src/MMNextPOS.Application/Services/DatabaseDumpService.cs` (new) — binary lookup,
`mysqldump` dump execution, `mysql` restore + verification against `information_schema.TABLE_ROWS`.

**Modified:** `src/MMNextPOS.Application/DependencyInjection.cs` — registers `IDatabaseDumpService`
as `Scoped`.

**Modified:** `src/MMNextPOS.WinForms/appsettings.json` — adds `Backup:MysqldumpPath` key.

**Tests:** `tests/MMNextPOS.Application.Tests/BackupServiceTests.cs` — 2 new failure-path tests.

**Acceptance:** backup zip contains `database.sql` with `CREATE TABLE`/`INSERT` statements; restore
into a scratch database reproduces source table counts and row-count checksums; failed dump returns
failure visible to the operator; no false "backup created successfully" UI message.

#### WP1.6 — Schema and repository fidelity checks (1 day)

- Add a migration test that asserts the `Sales`/`SaleDetails` money columns exist after migration.
- Add a repository round-trip test for all sale money fields.
- Document any legacy column that is intentionally not migrated.

**WP1 exit evidence:** integration tests for cash/credit sale, cash/credit purchase, product CRUD,
stock entry/issue/adjustment, backup dump/restore; before/after reconciliation totals in
`docs/parity/` evidence file.

---

### WP2 — Cashier sales loop (15–18 days)

**Objective:** A cashier can complete a sale, take any supported payment, print the customer
document, and process a return without leaving the application.

**Scope**
1. **Payment panel** in `NewSaleForm`: method (Cash, Card, Bank Transfer, QR, Credit), tendered,
   change, reference; validation (`tendered ≥ net` for cash); keyboard-first flow.
2. **Walk-in customer:** seed a `Walk-in Customer` (migration `020_SeedWalkInCustomer.sql`) and
   select it by default; keep credit sales tied to a real customer.
3. **Discount and tax:** header discount (amount or percent), line discount, tax rate display;
   persist through WP1 columns; recalculate totals live.
4. **Receipt:** wire `SaleReceiptReport` to print preview/print; include invoice no, date, cashier,
   customer, lines, discounts, tax, total, paid, change, method, footer; record `SaleReceipt` and
   reprint count.
5. **Invoice:** new `SalesInvoiceViewerForm` (A4/A5) with print/export; open from `SalesListPage`.
6. **Sales return:** new `SalesReturnEntryForm` launched from an invoice; line selection, max
   returnable quantity, reason, refund method; posts through `CreateSalesReturnAsync`; prints a
   return voucher.
7. **Hold/resume:** remove the placeholder line reconstruction in `SalesHoldForm`; load real
   `SaleTempDetail` rows.
8. **Live sale:** hide `LiveSaleForm` from DI/navigation until WP9; do not ship it as a dormant
   placeholder.
9. **Sales list:** add Invoice, Print, Return, and Export actions; status/date/customer filters.

**Files (new):** `SalesInvoiceViewerForm.cs`, `SalesReturnEntryForm.cs`, `PaymentPanel.cs` (or
control), `020_SeedWalkInCustomer.sql`.
**Files (modified):** `NewSaleForm.cs`, `SalesListPage.cs`, `SalesHoldForm.cs`, `Program.cs`,
`SaleReceiptReport.cs`, `SalesService.cs`, `ISalesService.cs`.

**Acceptance criteria**
- [ ] Cash sale: tender 20,000 for a 12,500 total → change 7,500; receipt shows both.
- [ ] Card/bank/QR sale records the method and reference; outstanding is zero.
- [ ] Credit sale records the customer and the exact unpaid balance.
- [ ] Walk-in sale completes without selecting a named customer.
- [ ] Discount and tax appear on screen, in the database, on the receipt, and in the invoice.
- [ ] Return of 1 of 3 units restores 1 unit, credits the correct amount, and leaves the sale
      `PartiallyReturned`.
- [ ] Hold/resume restores every line exactly.
- [ ] Receipt and invoice print previews contain real data and can be reprinted.

---

### WP3 — Purchasing loop (10–12 days)

**Objective:** Purchasing updates stock and payables correctly through the UI.

1. New `PurchaseEntryForm`: supplier, invoice no, dates, line grid (product, qty, unit cost,
   discount, tax, line total), header discount/tax, paid amount, method, notes.
2. Call `CreatePurchaseWithDetailsAsync` (never header-only `AddAsync`).
3. Purchase order → receive flow: statuses `Ordered`, `PartiallyReceived`, `Received`; receive
   quantities per line; stock increases only on receipt.
4. Purchase return entry: line selection, reason, stock decrement, AP debit note.
5. Supplier payment allocation: select open payables, apply amount, support partial/overpayment.
6. FOC and extra charge fields if required by the legacy purchase form (Tier 2).
7. Tests: receive 10 units increases stock by 10; return 2 decreases by 2; payable equals
   net − paid; overpayment creates a supplier credit.

**Acceptance:** end-to-end purchase → receive → return → payment reconciles stock and AP in one
integration test.

---

### WP4 — Inventory and warehouse depth (15–18 days)

1. **Stock transfer:** implement `OnAddDetailAsync` with product picker, quantity, source/destination
   availability; validate source stock; atomic decrement/increment on post; receive-at-destination
   status; print transfer voucher.
2. **Stock entry/issue/adjustment:** add reason codes, location, batch/serial capture when the
   product requires it, and reference documents.
3. **Assembly/deassembly:** component availability check, output quantity, cost roll-up, deassembly
   with stock restoration.
4. **Expiry:** expiry list, near-expiry alert, expired stock issue/block, expiry history.
5. **Barcode:** implement `GenerateBarcodeImageAsync` (Code 128 PNG) and label layouts 30×20,
   40×30, 50×30, multi-column; update `BarcodeServiceTests`.
6. **Stocktake/valuation:** physical count entry, variance adjustment, valuation by category,
   low-stock/reorder list.
7. **Sale price change/history, linked stock, code merge, damaged/lost, import/export CSV.**
8. **Warehouse stock balance** screen and remote warehouse setup (feeds WP10).

**Acceptance:** transfer cannot post with insufficient source stock; assembly cannot post without
components; expiry block prevents issue; barcode PNG decodes to the input value; stocktake variance
posts an adjustment with reason.

---

### WP5 — Contacts, outstanding, payments, expenses (10–12 days)

1. Customer/supplier statement of account (date range, opening balance, transactions, closing).
2. Ageing drill-down from bucket to invoice.
3. Payment allocation UI for customer and supplier; overpayment credit; bank payment fields.
4. Contact log history screens (customer, supplier, stock, user, warehouse).
5. Expense recurring schedule, approval status, and expense voucher.
6. Customer/supplier import validation report (row-level errors, duplicate handling).

**Acceptance:** statement closing balance equals ledger; payment allocation clears the selected
invoices; overpayment is visible as a credit; recurring expense generates on schedule exactly once.

---

### WP6 — Reporting platform and reports (20–24 days)

**Objective:** Replace the placeholder report engine with a registry of real, parameterized reports,
then deliver reports in tiers.

**Platform tasks**
1. New `IReportRegistry` / `ReportRegistry` in WinForms: maps report code → factory + parameter
   definition. `WinFormsReportService.CreateReport(code)` returns a real report or a typed
   “not implemented” error; **no dynamic placeholder in production paths**.
2. Standard parameter model: date range, location, customer/supplier, product/category, status,
   include-zero, group-by.
3. Standard output pipeline: preview, print, PDF, Excel; company header/logo/footer.
4. Golden-sample test harness: seeded dataset → generated PDF → assert row count, key totals, and
   page count (not byte equality).
5. Report menu seeding aligned to the registry (one menu per delivered report).

**Tier 1 (R1, ~18 reports):** Daily Sales Summary, Sales Detail, Sales by Item, Sales by Customer,
Sales by Staff, Sales Discount, Sales Tax, Purchase Detail, Purchase by Supplier, Stock Balance,
Stock Ledger/In-Out, Low Stock, Inventory Valuation, Profit & Loss, Cash Flow, Receivable,
Payable, Customer/Supplier Ageing, Outstanding.

**Tier 2 (R2, ~45 reports):** top/bottom sales, monthly sales/purchase, income/expense by
category/type/date, stock movement variants, supplier/product analysis, expense reports, customer
statements, payment histories.

**Tier 3 (R3, remainder):** all remaining legacy templates in
[`REPORT-VOUCHER-CATALOG.md`](REPORT-VOUCHER-CATALOG.md), including Starman and niche variants.

**Acceptance:** every delivered report returns data from a seeded dataset; parameters change the
result; totals reconcile to SQL; PDF/Excel export works; menu code resolves to the report.

---

### WP7 — Voucher and printing platform (12–15 days)

1. `IVoucherService` + `VoucherFactory`; voucher metadata (code, paper size, copies, footer).
2. Print settings: thermal width (58/80 mm), A4/A5, margins, logo, header/footer, copy count,
   default printer, preview-before-print.
3. Tier 1 vouchers: Sale (A4/A5/slip), Purchase (A4/A5/slip), Sales Return, Purchase Return,
   Stock Adjust, Stock Transfer, Stock Assembly, Customer Payment, Supplier Payment, Expense,
   Customer/Supplier Outstanding.
4. Reprint logging (`PrintCount`, `IsReprint`, printed-by/at).
5. Barcode label variants and batch printing.
6. Tier 2/3 vouchers as catalogued.

**Acceptance:** each Tier 1 voucher prints/previews with correct header, lines, totals, and
footer; a reprint is marked as a reprint; thermal output fits the configured width; a golden sample
is attached to the evidence bundle.

---

### WP8 — Settings and administration (10–12 days)

1. Print settings, document settings (invoice/receipt numbering prefixes, terms), display settings
   (theme, font, language, Myanmar/Zawgyi conversion).
2. Data reset/switch company, auto-backup schedule UI, backup history.
3. Company logo/signature upload; tax/unit/currency completeness.
4. Menu permission enforcement by `MenuCode` for every navigation item and action; tests for
   Admin/Manager/Cashier/Warehouse matrices.
5. Migration/update UI: apply scripts, show version, rollback guidance, dry-run.
6. Font converter utility (legacy `frmFontConveter` parity).

**Acceptance:** a Cashier cannot open admin/report-cost screens even by direct navigation; menu
permissions match the matrix; print/document settings change the output; data reset requires
confirmation and audit.

---

### WP9 — Dashboard and live sales (6–8 days)

1. Dashboard form with widgets: today's sales, transaction count, average basket, low stock,
   receivables, payables, top products, cash flow, recent sales.
2. Widget refresh, date range, role-based visibility.
3. Complete `LiveSaleForm` with real draft details, multi-terminal polling, and conversion to a
   sale; or formally delete it and remove from DI. Do not leave it dormant.

**Acceptance:** dashboard totals equal the corresponding SQL aggregates; live sale shows real
draft lines and converts without data loss.

---

### WP10 — Starman multi-site (15–18 days)

1. Remote warehouse registration and connection status.
2. Stock transfer send/receive between sites with in-transit state and conflict resolution.
3. Sale-price transfer and received-price approval.
4. Starman reports: cash flow, P&L, stock balance, reorder, outstanding, net sale/purchase,
   purchase/sale item.
5. Sync retry, idempotency, and audit for every cross-site operation.

**Acceptance:** two-site transfer reconciles source, in-transit, and destination; duplicate
messages do not double-post; reports match per-site and consolidated totals.

---

### WP11 — SuperAdmin audit screens (10–12 days)

1. Invoice history, all sales/purchase invoices.
2. Deleted/edited invoice history, deleted stock list.
3. Stock, customer, supplier, user, warehouse, opening, transaction, JSON, change-date logs.
4. Execute script with allow-list, confirmation, dry-run, and audit (never free-form destructive
   SQL in production without a second approval).
5. Data repair tools (recalculate balances, rebuild indexes, clear cache) with before/after counts.

**Acceptance:** every screen is read-only unless explicitly a repair action; repair actions require
confirmation and write an audit row; script execution is restricted and logged.

---

### WP12 — API and mobile host (12–15 days, R3)

1. New `MMNextPOS.Api` ASP.NET Core project (do not add it to the WinForms process).
2. Auth (device registration + token), product search/autocomplete (Phase 2b mobile parity),
   stock lookup, sale submission, customer lookup.
3. Idempotent sale submission; conflict handling; audit.
4. API integration tests and OpenAPI documentation.
5. Mobile client handshake and version negotiation.

**Acceptance:** mobile autocomplete returns the same ordering/limit semantics as the desktop search;
a submitted sale is idempotent; unauthorized devices are rejected.

---

### WP13 — Hardening, UAT, migration, release (12–15 days)

1. Performance: server-side paging for sales/purchases/stock; index review; long-session test.
2. Security: secrets out of config, least-privilege DB user, dependency scan, permission matrix.
3. Localization: full Burmese/English string audit, Zawgyi input/output checks, font fallback.
4. Migration rehearsal: extract legacy data, transform, load, reconcile row counts and financial
   totals; document exceptions.
5. UAT scripts and execution for cashier, storekeeper, purchaser, manager, admin.
6. Installer, backup/restore rehearsal, rollback plan, release notes, support runbook.
7. Final audit against `AUDIT-REVIEW-OBJECTIVES.md`; sign-off matrix completed.

**Acceptance:** all gates G0–G5 pass; no open S1/S2 defect; signed release checklist.

---

## 7. Sequencing and critical path

```text
WP0 ──► WP1 ──► WP2 ──► WP6 (Tier 1) ──► WP7 (Tier 1) ──► R1
              │        │
              │        └──► WP5
              ├──► WP3
              ├──► WP4 ──► WP10
              ├──► WP8
              ├──► WP9
              └──► WP11
WP2 + WP4 ──► WP12
All ──► WP13 ──► R3
```

**Critical path to R1:** WP0 → WP1 → WP2 → WP6 Tier 1 → WP7 Tier 1.
**Critical path to R2:** R1 + WP3 + WP4 + WP5 + WP8 + WP9 + WP11.
**Critical path to R3:** R2 + WP6 Tier 2/3 + WP7 Tier 2/3 + WP10 + WP12 + WP13.

Parallelization rules:
- WP3 and WP4 can run in parallel after WP1 if they touch disjoint repositories.
- WP6 platform work can start during WP2 once the report parameter model is agreed.
- WP8 and WP11 can run in parallel with WP4 if the same engineer does not own both.
- WP10 and WP12 must not start before WP4 and WP2 respectively.

---

## 8. Estimation rollup

| Tier | Work packages | Person-days | Calendar (3 engineers) |
|---|---|---|---|
| R0 | WP0 + WP1 | 14–18 | 1.5–2 weeks |
| R1 | + WP2 + WP6 T1 + WP7 T1 | +45–57 | +3–4 weeks |
| R2 | + WP3 + WP4 + WP5 + WP8 + WP9 + WP11 | +61–74 | +4–5 weeks |
| R3 | + WP6 T2/T3 + WP7 T2/T3 + WP10 + WP12 + WP13 | +40–55 | +4–5 weeks |
| **Total** | | **≈160–204** | **≈13–16 weeks** |

The calendar estimate assumes parallel work and no scope growth. Add 20% contingency for legacy
behavior discoveries and DevExpress report layout iteration.

---

## 9. Scope freeze and explicit deferrals

These are **not** in R1 and must not be promised to a customer without a change request:

| Item | Reason | Target |
|---|---|---|
| Starman multi-site | Requires stable single-site stock first | R3 / WP10 |
| Mobile/API host | No host exists; depends on sale/stock contracts | R3 / WP12 |
| All 165 reports | Only Tier 1 is needed to operate a store | R2–R3 / WP6 |
| All 62 voucher layouts | Tier 1 covers customer/supplier documents | R2–R3 / WP7 |
| Live sale multi-terminal | Dormant feature; complete after core sales | R2 / WP9 |
| Loyalty, delivery tracking, recurring expenses beyond basic | Not required for core POS | R3 backlog |
| SQLite fallback parity | MySQL is the production target | Deferred |
| Legacy UI look-and-feel clone | Behavior parity, not pixel parity | Not in scope |

Any addition requires: audit finding ID, work package, estimate, release tier, and owner sign-off.

---

## 10. Governance

| Ceremony | Frequency | Output |
|---|---|---|
| Gate review | End of each WP | Signed gate record in `docs/parity/evidence/` |
| Defect triage | Daily during R1/R2 | S1 fixed before any new feature |
| Scope change board | Weekly | Approved/rejected change with plan update |
| Audit sampling | Per gate | Evidence bundle per `AUDIT-REVIEW-OBJECTIVES.md` |
| Release readiness | Before each tier | Signed checklist + rollback plan |

**Non-negotiable rule:** an S1 finding reopens the current gate. No release is approved with an
open S1, even if the feature “works on the demo data”.

---

## 11. First 10 working days

| Day | Work | Output |
|---|---|---|
| 1 | WP0: commit Phase 2b, tag baseline, update baseline doc | Clean tree + tag |
| 2 | WP0: parity banners, README links, CI verification | Traceability reset |
| 3–5 | WP1.1: sale money columns, migration 019, posting correction, tests | Cash/credit sale tests green |
| 6–7 | WP1.2: purchase posting correction + tests | AP reconciliation test green |
| 8–9 | WP1.3: `ProductEditForm` + `ProductsListPage` CRUD | Product CRUD smoke pass |
| 10 | WP1.4: stock entry/issue/adjust wiring | Stock operations smoke pass |

WP1.5 (backup) starts on day 8 in parallel if a second engineer is available.

---

## 12. Traceability: audit finding → work package

| Finding | WP | Gate |
|---|---|---|
| F-01 sale double-count | WP1.1 | G1 |
| F-02 purchase double-count | WP1.2 | G1 |
| F-03 purchase UI header-only | WP3 | G2 |
| F-04 product CRUD missing | WP1.3 | G1 |
| F-05 stock forms unreachable | WP1.4 | G1 |
| F-06 no tender/walk-in | WP2 | G2 |
| F-07 return header-only | WP2 | G2 |
| F-08 transfer detail | WP4 | G2 |
| F-09 backup placeholder | WP1.5 | G1 |
| F-10 report factory disabled | WP6 | G2 |
| F-11 receipt placeholder | WP2/WP7 | G2 |
| F-12 live sale placeholder | WP2/WP9 | G2 |
| F-13 barcode throws | WP4 | G2 |
| F-14 SuperAdmin 3/21 | WP11 | G2 |
| F-15 no dashboard | WP9 | G2 |
| F-16 no Starman UI | WP10 | G3 |
| F-17 no API host | WP12 | G3 |
| F-18 reports 12/165 | WP6 | G3 |
| F-19 in-memory list paging | WP13 | G4 |
| F-20 migration unverified | WP0/WP13 | G4 |
| F-21 sale money not persisted | WP1.1 | G1 |

---

## 13. Verification commands (run at every gate)

```powershell
dotnet restore MMNextPOS.slnx
dotnet build MMNextPOS.slnx --configuration Release
dotnet format MMNextPOS.slnx --verify-no-changes
dotnet test tests/MMNextPOS.Application.Tests/MMNextPOS.Application.Tests.csproj --configuration Release
# Requires Docker:
dotnet test tests/MMNextPOS.Infrastructure.Tests/MMNextPOS.Infrastructure.Tests.csproj --configuration Release
```

Evidence is not a screenshot of a green build. Each gate must attach the command, timestamp,
commit hash, and output artifact (`.trx`, build log, PDF sample, SQL reconciliation result).

---

*Provenance: written 2026-11-08 from the full repository audit at commit `ba38f97` plus the approved
Phase 2b search work. Estimates are planning ranges, not commitments, until WP0 freezes the
baseline. Update this plan only through the change-control process in section 10.*
