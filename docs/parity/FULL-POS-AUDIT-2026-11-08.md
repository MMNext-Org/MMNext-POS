# MMNext POS — Full POS Parity Audit (2026-11-08)

**Status:** Authoritative release-planning audit. Where this document conflicts with
`PARITY-MATRIX.md` or `Legacy-Module-Inventory.md`, **this document wins** until a newer
audit supersedes it.

| Item | Value |
|---|---|
| Audit date | 2026-11-08 |
| Baseline commit | `ba38f97` plus uncommitted Phase 2b search changes (12 modified, 3 untracked files) |
| Build baseline | `dotnet build MMNextPOS.slnx --configuration Release` → **0 warnings, 0 errors** |
| Unit-test baseline | `MMNextPOS.Application.Tests` → **338 passed, 0 failed** |
| Integration-test baseline | Not executed locally — Docker is not installed. Suites exist for MySQL 8.0 Testcontainers. |
| Legacy reference | `J:\FusionPOS\Debug\FusionPOS.exe` + decompiled source in `J:\Project 1\FusionPOS` + `Debug\DBScript\updatescript.sql` |
| Method | Static source inspection of both codebases, class inventory, migration/schema comparison, build/test execution, REA evidence already captured for Phase 2b |
| Scope | Domain, Infrastructure, Application, WinForms, tests, 19 SQL migrations; all 14 legacy UI modules, reports, vouchers, settings, administration |

---

## 1. Executive verdict

**MMNext POS is not releasable as a complete POS today.** The data and service foundation is
substantially built, but the cashier, purchasing, inventory, reporting, voucher, and administration
workflows are not end-to-end complete. The most dangerous issue is not a missing screen: it is a
**financial double-count in sales and purchase posting** (Finding F-03).

| Dimension | What the repository actually shows | Verdict |
|---|---|---|
| Architecture and data layer | 4 projects, 81 domain model files, 146 repository-layer files, 19 migrations, 82 tables | **Strong foundation** |
| Business services | ~75 service implementations; sales/purchase posting is transactional and audit-logged | **Implemented — needs QA** |
| Cashier sales flow | No tender/payment capture, no walk-in, discount/tax not exposed, receipt is a message box | **Partial — not production-usable** |
| Accounts receivable / payable | Sale posts full payment **and** a full open outstanding; payment is never applied | **Critical defect** |
| Product master | `ProductsListPage` is read-only; no `ProductEditForm` exists | **Missing CRUD** |
| Inventory operations | Stock entry/issue/adjustment forms exist but are unreachable; transfer detail entry is unimplemented | **Placeholder / Partial** |
| Purchasing | List page saves a header only; no line items, no stock receipt through the UI | **Partial** |
| Sales returns | Header-only form; detail service exists but is not wired | **Partial** |
| Reporting | 12 concrete report classes vs 165 legacy report names; `CreateReport` returns `null`; fallback is a placeholder PDF | **Missing** |
| Vouchers / printing | 0 dedicated voucher implementations vs 62 legacy voucher classes; sale print is `XtraMessageBox` text | **Missing** |
| Administration | 1 SuperAdmin form with 3 tabs vs 21 legacy screens; backup dump/restore are placeholders | **Partial / Placeholder** |
| Dashboard, Starman, API/mobile | Services/models exist for some; no UI or host | **Missing** |

**Workflow-level completion estimate: ~30–35%.** This is deliberately lower than the
layer-surface estimate (models/repositories/services ≈ 70–80%) because a POS is judged by
completed transactions, not by classes.

---

## 2. Status taxonomy used by this audit

| Status | Definition |
|---|---|
| `Verified` | Implementation exists, has scenario evidence, and matches legacy intent. |
| `Implemented—needs QA` | Code exists and is plausible, but parity/edge-case evidence is absent. |
| `Partial` | Main path exists; one or more required workflows, validations, or outputs are missing. |
| `Placeholder` | A control or method exists but returns fake/static data, throws, or does nothing. |
| `Missing` | No usable replacement exists. |
| `Deferred` | Explicitly postponed with an owner-approved reason and target work package. |

`Placeholder` is added to the existing taxonomy because several current matrix entries mark
placeholder behavior as “Implemented”. That overstatement is the main reason this audit exists.

---

## 3. Baseline evidence

| Check | Result | Evidence |
|---|---|---|
| Release build | Pass, 0 warnings / 0 errors | `dotnet build MMNextPOS.slnx -c Release` (2026-11-08) |
| Unit tests | 338/338 pass | `dotnet test tests/MMNextPOS.Application.Tests` |
| Migrations present | 19 files, `000`–`018` | `src/MMNextPOS.Infrastructure/Migrations/` |
| Migrations applied in tests | Not run locally | Docker/Testcontainers unavailable |
| Working tree | Dirty: Phase 2b search + migration 018 | `git status --short` |
| Legacy MySQL on `localhost:3309` | Not running | `Test-NetConnection` failed |
| Legacy schema scripts | `updatescript.sql` ≈ 2.3 MB, 60 `CREATE TABLE` statements | `J:\FusionPOS\Debug\DBScript\updatescript.sql` |

The dirty working tree is itself a release risk: the approved Phase 2b work must be committed and
tagged before a completion baseline can be declared (Work Package WP0).

---

## 4. Module-by-module findings

### 4.1 Sales — 18 legacy UI files

| Legacy component | Current replacement | Status | Evidence / gap |
|---|---|---|---|
| `ucSales` | `SalesListPage` | **Partial** | List, date filter, resume draft, void exist (`SalesListPage.cs:123`, `:163`). No invoice view, no print from list, no return-from-invoice action. |
| `frmSalesEdit` | `NewSaleForm` | **Partial** | Product search/barcode and line editing exist. Customer is mandatory (`NewSaleForm.cs:634`); sale header has no discount/tax/net fields (`:664`); no tender, change, or payment method. |
| `ucSalesHold` | `SalesHoldForm` | **Partial** | Resume flow works, but line loading is explicitly a placeholder (`SalesHoldForm.cs:357`). |
| `ucliveSaleMain`, `ucLiveSales`, `frmLiveSalesEdit` | `LiveSaleForm` | **Placeholder** | Draft lines are fabricated from the net amount (`LiveSaleForm.cs:364`); form is registered but not reachable from `MainForm`. |
| `ucSalesReturn`, `ucSalesReturnMain`, `ucSalesReturnInvoice`, `frmSalesReturnBySalesInvoice` | `SalesReturnEditForm` + `SalesReturnsListPage` | **Partial** | Form edits header fields only; detail entry and stock/credit posting are not exposed. Service already supports line-level returns (`SalesService.cs:398`+). |
| `ucSalesInvoice`, `ucSalesHistory`, `ucLiveSaleHistory` | none | **Missing** | No invoice viewer/history screen. |
| `frmBankPayment`, `frmDelivery`, `frmRemark` | none | **Missing** | No bank payment, delivery, or remark capture in sale flow. |

**Sales receipt:** `NewSaleForm.PrintReceiptAsync` shows a text receipt in `XtraMessageBox`
(`NewSaleForm.cs:796-799`). There is no printer selection, no preview, no PDF/thermal output.

### 4.2 Inventory — 46 legacy UI files

| Area | Current replacement | Status | Evidence / gap |
|---|---|---|---|
| Product master | `ProductsListPage` | **Missing CRUD** | `OnEditAsync` and `DeleteAsync` are empty (`ProductsListPage.cs:48-57`); no `ProductEditForm` exists; New button does nothing. |
| Stock entry | `StockEntryForm` | **Placeholder (unwired)** | Form is functional but has zero references outside itself; not registered in DI or navigable. |
| Stock issue | `StockIssueForm` | **Placeholder (unwired)** | Same as above. |
| Stock adjustment | `StockAdjustmentForm` | **Placeholder (unwired)** | Same as above. |
| Stock movements | `StockMovementsListPage` + `StockMovementEditForm` | **Partial** | Reachable from `MainForm`; header + detail grid exist. No approval/reversal workflow. |
| Stock transfer | `StockTransfersListPage` + `StockTransferEditForm` | **Placeholder** | “Add detail functionality to be implemented.” (`StockTransferEditForm.cs:224`). |
| Assembly / BOM | `AssembliesListPage` + `AssemblyEditForm` | **Partial** | Wired and persists through `IInventoryService`. No deassembly, no component availability validation. |
| Barcode image | `BarcodeService.GenerateBarcodeImageAsync` | **Placeholder** | Throws `NotImplementedException` (`BarcodeService.cs:127-128`). |
| Expiry | `ExpiryManagementService` | **Missing UI** | Service exists; no expiry list/history screen. |
| Import/export, code merge, sale-price change/history, linked stock, reorder, damaged/lost, stocktake, valuation | none | **Missing** | No UI for these legacy workflows. |

### 4.3 Purchasing — 12 legacy UI files

| Area | Current replacement | Status | Evidence / gap |
|---|---|---|---|
| Purchase entry | `PurchasesListPage` + `PurchaseEditForm` | **Partial** | Form has header fields only; list page calls `_service.AddAsync(entity)` (`PurchasesListPage.cs:59`) instead of the transactional `CreatePurchaseWithDetailsAsync`, so no stock, no detail rows, no AR/AP posting occurs from the UI. |
| Purchase returns | `PurchaseReturnsListPage` + `PurchaseReturnEditForm` | **Partial** | Header-only form; direct `AddAsync`/`UpdateAsync`, no detail or stock reversal. |
| Purchase order / receive | none | **Missing** | Service supports receive (`PurchaseService.cs:266`+); no UI. |
| Supplier payment / bank payment | `PaymentsListPage` + `PaymentEditForm` | **Partial** | Generic payment CRUD; no supplier allocation flow. |
| FOC, extra charge, purchase discount | none | **Missing** | Legacy purchase variants not represented. |

### 4.4 Outstanding, payments, expenses — 11 legacy UI files

| Area | Current replacement | Status | Evidence / gap |
|---|---|---|---|
| Customer/supplier outstanding | `OutstandingListPage` + `OutstandingForm` | **Partial** | Lists and manual operations exist; payment application exists in service (`OutstandingService.cs:96`) but is not wired to sale completion. |
| Payments | `PaymentsListPage` + `PaymentEditForm` | **Partial** | Generic CRUD; no invoice allocation, no overpayment handling UI. |
| Customer/supplier statements | none | **Missing** | No statement screen; no legacy `RptCustomerStatement` / `RptSupplierStatement` equivalent. |
| Expenses | `ExpensesListPage`, `ExpenseEditForm`, summary forms | **Partial** | CRUD + monthly summary exist; recurring expenses and voucher output missing. |

### 4.5 Warehouse and Starman — 15 + 35 legacy UI files

| Area | Current replacement | Status | Evidence / gap |
|---|---|---|---|
| Warehouse stock | `StockTransfersListPage`, `StockMovementsListPage` | **Partial** | Transfers cannot capture detail lines. No warehouse stock-balance screen. |
| Remote warehouses | `RemoteWarehouse` model/repository | **Missing UI** | No setup or synchronisation screen. |
| Starman reports | `Star*` models + repositories | **Missing UI** | Eight `Star*` report models exist; no Starman dashboard or report screens. |
| Starman stock transfer / sale-price transfer | `StarStockTransferReceived`, `StarSalePriceTransfer` models | **Missing UI** | No workflow screens. |

### 4.6 Contacts — 9 legacy UI files

| Area | Current replacement | Status | Evidence / gap |
|---|---|---|---|
| Customer/supplier CRUD | `CustomersListPage`, `CustomerEditForm`, `SuppliersListPage`, `SupplierEditForm` | **Implemented—needs QA** | CRUD + CSV import present. No log history, no statement, no ageing drill-down. |
| Customer/supplier ageing | `CustomerAgeingReport` | **Partial** | Report exists; no legacy-equivalent statement of account. |
| Contact logs | none | **Missing** | `t_sale_customerlog`, `t_purchase_supplierlog` equivalents not exposed. |

### 4.7 Dashboard — 3 legacy UI files

| Area | Current replacement | Status | Evidence / gap |
|---|---|---|---|
| Dashboard | `DashboardService`, `DashboardWidget` model | **Missing UI** | No dashboard form; `MainForm` has no dashboard navigation. |

### 4.8 Reports — 165 unique legacy report class names

| Fact | Evidence |
|---|---|
| Legacy report templates | 165 unique `rpt*` class names (310 files because of duplicate source trees) |
| Current concrete report classes | 12 (`BarcodeLabels`, `CashFlow`, `CustomerAgeing`, `DailySaleSummary`, `Outstanding`, `ProfitLoss`, `PurchaseInvoice`, `SaleHistory`, `SaleInvoice`, `SaleReceipt`, `StockList`, `StockMovement`) |
| Report factory | `WinFormsReportService.CreateReport` returns `null` (`Services/ReportService.cs:254-258`) |
| Fallback output | Dynamic XtraReport containing only a title, timestamp, and parameter dump (`Services/ReportService.cs:183`+) |
| Seeded report menus | 10 (`002_SeedDefaultData.sql:85-100`) |
| Report engine coverage | **~7% of legacy report templates**; even implemented classes are single-layout approximations |

**Status: Missing for any release that promises legacy report parity.** See
`REPORT-VOUCHER-CATALOG.md` for the full template list and tiering.

### 4.9 Vouchers and printing — 62 legacy voucher files

| Fact | Evidence |
|---|---|
| Legacy voucher classes | 62 files; union with reports = 166 unique templates |
| Current dedicated voucher classes | 0 |
| Sale receipt | Text `XtraMessageBox` (`NewSaleForm.cs:796-799`) |
| Printer/layout settings | No print-setting UI; no thermal/A4/A5 selection; no preview pipeline |
| Barcode labels | `BarcodeLabelsReport` exists; single layout only, no size variants (30×20, 40×30, 50×30, multi-column) |

**Status: Missing.** Voucher output is the most visible customer-facing gap and must be treated as
P0 for a cashier release, not as a reporting afterthought.

### 4.10 Settings — 28 legacy UI files

| Area | Current replacement | Status |
|---|---|---|
| Company, currency, category, unit, group, tax, discount, location, language, theme, user, role, email | list pages/forms exist | **Implemented—needs QA** |
| Print settings, document settings, display settings | none | **Missing** |
| Myanmar font converter | `MyanmarFontVerificationService` (verification only) | **Partial** |
| Data reset/switch, auto-backup, backup/restore UI | `BackupsListPage` + placeholder service | **Placeholder** |
| Data migration | `MigrationsListPage` + `MigrationService` | **Partial** |

### 4.11 SuperAdmin — 21 legacy UI files

| Area | Current replacement | Status |
|---|---|---|
| Change-date log | `SuperAdminForm` tab 1 | **Partial** |
| Security audit | `SuperAdminForm` tab 2 | **Partial** |
| Maintenance (cache/index/vacuum) | `SuperAdminForm` tab 3 | **Partial** |
| Invoice/deleted/edited/stock/customer/supplier/user/warehouse/opening/JSON/transaction log screens (≈19) | none | **Missing** |
| Execute script | none | **Missing** |

### 4.12 License, menus, API/mobile

| Area | Current | Status |
|---|---|---|
| License activation/registration | `LicenseRegistrationForm`, `LicenseGuard`, device fingerprint | **Implemented—needs QA** |
| Menu permissions | `MenuRole` model/service; role-based navigation in `MainForm` | **Partial** — screen-level role checks exist, menu-code permission enforcement unverified |
| API controllers / mobile sync | none | **Missing** — no HTTP host exists |
| Mobile autocomplete/search API | deferred in Phase 2b | **Deferred** |

---

## 5. Critical findings

Severity: **S1** = financial/data integrity or release blocker; **S2** = major workflow gap;
**S3** = parity/quality gap.

| ID | Sev | Finding | Evidence | Impact | Remediation |
|---|---|---|---|---|---|
| **F-01** | S1 | Completed sale posts a full cash `Payment` **and** an open `CustomerOutstanding` for the same total; the payment is never applied to the outstanding. | `SalesService.cs:169-184`, `:206-224`; `PaymentService.AddAsync` only inserts (`PaymentService.cs:37-47`) | Every sale leaves a phantom receivable; AR ageing, statements, and customer balances are wrong. | Apply payment to outstanding atomically, or create outstanding only for the unpaid portion. Add an integration test that asserts `Balance == 0` after a cash sale. |
| **F-02** | S1 | Purchase posting has the same double-count: full supplier outstanding plus full cash payment, with no allocation. | `PurchaseService.cs:173-190`, `:211-228` | Supplier balances and payables are overstated. | Same correction as F-01 for the AP convention. |
| **F-03** | S1 | Purchase UI never calls the transactional purchase-with-details service. | `PurchasesListPage.cs:53-63` calls `AddAsync` only | Receiving a purchase through the UI does not increase stock, create details, or post AP. | Replace with a line-item purchase form and `CreatePurchaseWithDetailsAsync`. |
| **F-04** | S1 | Product master is read-only; no create/edit/delete path. | `ProductsListPage.cs:48-57`; no `ProductEditForm.cs` | A new installation cannot add products; barcode, price, reorder settings cannot be maintained. | Add `ProductEditForm` + CRUD wiring (WP1). |
| **F-05** | S1 | Stock entry, issue, and adjustment forms are wired to `ProductsListPage` toolbar buttons and registered in DI via `ActivatorUtilities.CreateInstance<...>(_serviceProvider, product)`. Issue pre-checks `HasSufficientStockAsync` and blocks insufficient stock. Adjustment stores signed quantity for positive/negative deltas. Grid refreshes after each dialog. (WP1.4 complete.) | No references outside their own files; not in DI | Stock cannot be received, issued, or corrected from the UI. | Wire forms to product page / stock movements page and DI (WP1). ✅ Resolved in WP1.4. |
| **F-06** | S1 | Sale UI has no tender/payment capture and requires a customer. | `NewSaleForm.cs:634`, `:664-671` | Cannot process cash tendering/change or walk-in sales; payment method is hard-coded to cash in the service. | Add payment panel (method, tendered, change), walk-in customer support, and pass payment intent to the service. |
| **F-07** | S1 | Sales return UI is header-only; line-level return service is not exposed. | `SalesReturnEditForm.cs:62-98`; `SalesService.cs:398+` | Returns cannot restore stock or credit customers through the UI. | Build return-from-invoice flow with line selection (WP2). |
| **F-08** | S1 | Stock transfer detail entry is explicitly unimplemented. | `StockTransferEditForm.cs:224` | Transfers cannot move stock. | Implement product picker + detail grid + validation (WP4). |
| **F-09** | S1 | Backup dump and restore are placeholders that report success. | `BackupService.cs:135-145` (restore returns `true`), `:162-168` (dump writes a comment) | Operators believe they have backups when they do not. This is a data-loss trap. | Implement real `mysqldump`/restore with verification, or fail loudly and disable the action until implemented. |
| **F-10** | S1 | Report factory is disabled; fallback is a placeholder document. | `Services/ReportService.cs:254-258`, `:183+` | Reports presented to users contain no business data. | Build a report registry bound to real report classes; remove the dynamic fallback for production menu codes. |
| **F-11** | S2 | Receipt printing is a message box, not a printer/preview pipeline. | `NewSaleForm.cs:768-808` | Customer receipts cannot be issued. | Implement thermal/A4 receipt via existing `SaleReceiptReport` + preview/print (WP2/WP8). |
| **F-12** | S2 | `LiveSaleForm` fabricates draft lines and is unreachable. | `LiveSaleForm.cs:364`; no `MainForm` navigation | Dead code that looks like a feature. | Finish or remove; do not ship dormant placeholder screens. |
| **F-13** | S2 | `BarcodeService.GenerateBarcodeImageAsync` throws. | `BarcodeService.cs:127-128`; tests assert the exception | Barcode label printing cannot use the service path. | Implement a renderer or delegate to the DevExpress barcode control in WinForms; update tests. |
| **F-14** | S2 | SuperAdmin covers 3 of 21 legacy screens. | `SuperAdminForm.cs:62-66` | Audit/invoice/log investigation workflows are unavailable. | Tier the 19 missing screens (WP11). |
| **F-15** | S2 | No dashboard UI. | No `DashboardForm`; `MainForm` has no dashboard page | Operators lose the legacy at-a-glance view. | Build dashboard from `DashboardService` (WP9). |
| **F-16** | S2 | No Starman UI and no remote-warehouse workflow. | 8 `Star*` models; no screens | Multi-site parity absent. | WP10. |
| **F-17** | S2 | No API/mobile host. | No ASP.NET project; mobile models exist only as data | Mobile clients cannot connect; Phase 2b mobile search remains deferred. | WP12. |
| **F-18** | S2 | Only 10 report menus seeded; 12 concrete reports vs 165 templates. | `002_SeedDefaultData.sql:85-100`; `Reports/` | Report parity is ~7%; menu surface hides the gap. | WP7, tiered catalog. |
| **F-19** | S3 | List pages load full tables and filter in memory. | `ListPage.GetFilteredItemsAsync` → `GetItemsAsync` → `GetAllAsync` in most pages | Performance/long-session risk as data grows. | Server-side paging/filtering for high-volume pages (WP13). |
| **F-20** | S3 | Legacy data migration is unverified. | MySQL on 3309 not running; no reconciliation test | Cutover from FusionPOS cannot be certified. | WP0/WP13 migration rehearsal with row/amount reconciliation. |
| **F-21** | S1 | Sale line discount/tax/line-total are calculated in memory but never persisted. | `Sales` has no discount/tax/net/paid columns (`001_InitialSchema.sql:277-286`); `SaleDetails` has no discount/tax/line-total columns (`:288-297`); repository inserts only four fields (`SaleRepository.cs:38`) | Line-level money breakdown is lost; receipts/reports cannot reconstruct the transaction; tax audit is impossible. | Migration 019 adds sales/detail money columns; repository persists them; tests assert round-trip. |

---

## 6. Non-functional findings

| Area | Finding | Risk |
|---|---|---|
| Transactions | Sales and purchase posting use `IUnitOfWork` and roll back on failure. Good. | Low |
| Audit | Create/update/delete paths call `IAuditService`. | Low |
| Concurrency | Stock uses `TryDecrementStockAsync` / `TryIncrementStockAsync`. Good. | Low |
| Migrations | 19 forward-only scripts; no down migrations; MySQL 8 test target vs MySQL 5.7 legacy production. | Medium |
| Test coverage | 338 unit tests, but no UI automation and no report-output assertions. Integration suites cannot run locally. | High |
| Formatting | `dotnet format --verify-no-changes` not verified in this audit. | Medium |
| Security | BCrypt password hashing, Turnstile, device fingerprint, license guard exist. Connection string with root password is in config. | Medium |
| Observability | Serilog + Seq/Elasticsearch sinks configured; no correlation-id standard. | Medium |
| Localization | Language model and `FormLocalizer` exist; Myanmar/Zawgyi coverage unverified in new UI. | Medium |
| Disposal | List pages and forms are DI-transient; `MainForm` disposes some pages. Full disposal audit absent. | Medium |

---

## 7. Parity scorecard (workflow-level)

| Module | Legacy surface | New status | Weighted completion |
|---|---|---|---|
| Sales | 18 screens | 3 partial, 1 placeholder, 14 missing | ~20% |
| Inventory | 46 screens | 4 partial/placeholder, 42 missing | ~12% |
| Purchasing | 12 screens | 2 partial, 10 missing | ~15% |
| Outstanding/Payments | 11 screens | 3 partial, 8 missing | ~25% |
| Warehouse | 15 screens | 2 partial, 13 missing | ~10% |
| Contacts | 9 screens | 2 implemented/QA, 7 missing | ~35% |
| Expenses | 1 screen + summaries | 3 partial | ~50% |
| Starman | 35 screens | 0 | 0% |
| Dashboard | 3 screens | 0 | 0% |
| Settings | 28 screens | ~13 partial/QA, 15 missing | ~40% |
| SuperAdmin | 21 screens | 1 partial (3 tabs) | ~15% |
| Reports | 165 templates | 12 approximations | ~7% |
| Vouchers | 62 templates | 0 dedicated | ~0% |
| License | 6 screens | 1 form + services | ~40% |
| Menus/permissions | 2 + roles | service + role navigation | ~50% |
| API/mobile | 6 controllers | 0 | 0% |

**Overall weighted completion ≈ 30–35%.** Treat any higher figure as layer coverage, not POS
completeness.

---

## 8. Evidence index

| Claim | File and location |
|---|---|
| Product page read-only | `src/MMNextPOS.WinForms/ProductsListPage.cs:48-57` |
| Stock forms unreferenced | `src/MMNextPOS.WinForms/StockEntryForm.cs`, `StockIssueForm.cs`, `StockAdjustmentForm.cs` (no external references) |
| Sale requires customer | `src/MMNextPOS.WinForms/NewSaleForm.cs:634-638` |
| Sale header lacks discount/tax | `src/MMNextPOS.WinForms/NewSaleForm.cs:664-671` |
| Receipt is a message box | `src/MMNextPOS.WinForms/NewSaleForm.cs:796-799` |
| Draft auto-save zeroes discount/tax | `src/MMNextPOS.WinForms/NewSaleForm.cs:732-735` |
| Live sale placeholder | `src/MMNextPOS.WinForms/LiveSaleForm.cs:364` |
| Hold-sale line placeholder | `src/MMNextPOS.WinForms/SalesHoldForm.cs:357` |
| Transfer detail unimplemented | `src/MMNextPOS.WinForms/StockTransferEditForm.cs:224` |
| Purchase UI calls header-only add | `src/MMNextPOS.WinForms/PurchasesListPage.cs:53-63` |
| Purchase form header-only | `src/MMNextPOS.WinForms/PurchaseEditForm.cs:233-243` |
| Sales return header-only | `src/MMNextPOS.WinForms/SalesReturnEditForm.cs:62-98` |
| Backup restore placeholder | `src/MMNextPOS.Application/Services/BackupService.cs:135-145` |
| Backup dump placeholder | `src/MMNextPOS.Application/Services/BackupService.cs:162-168` |
| Barcode image throws | `src/MMNextPOS.Application/Services/BarcodeService.cs:127-128` |
| Report factory disabled | `src/MMNextPOS.WinForms/Services/ReportService.cs:254-258` |
| Dynamic placeholder report | `src/MMNextPOS.WinForms/Services/ReportService.cs:183-240` |
| Sale posts outstanding + payment | `src/MMNextPOS.Application/Services/SalesService.cs:169-184`, `:206-224` |
| Payment does not allocate | `src/MMNextPOS.Application/Services/PaymentService.cs:37-47` |
| Purchase posts outstanding + payment | `src/MMNextPOS.Application/Services/PurchaseService.cs:173-190`, `:211-228` |
| Report menus seeded (10) | `src/MMNextPOS.Infrastructure/Migrations/002_SeedDefaultData.sql:85-100` |
| SuperAdmin 3 tabs | `src/MMNextPOS.WinForms/SuperAdminForm.cs:62-66` |
| No dashboard navigation | `src/MMNextPOS.WinForms/MainForm.cs:377-473` |

---

## 9. Limitations of this audit

1. **No live legacy database.** Findings about legacy behavior come from decompiled source and
   `updatescript.sql`, not from querying FusionPOS data.
2. **No Docker.** Infrastructure tests were not executed in this audit; they exist but their
   current result is unknown.
3. **No UI automation.** Screen-level behavior was inferred from source, not from running the
   WinForms app against a database.
4. **Report mapping is name-based.** A legacy report name does not prove field-level parity; each
   implemented report must still be compared against a legacy PDF/sample.
5. **Counts exclude designers and duplicated source trees.** Legacy file counts are primary UI
   files (`frm*`/`uc*` excluding `.Designer.cs`).

---

## 10. Consequence for planning

The completion program must be sequenced so that **no new screen is built on a broken financial
posting path**. Therefore:

1. WP0 freezes the baseline and commits Phase 2b.
2. WP1 corrects AR/AP posting and makes master data + stock operations usable.
3. WP2 completes the cashier sale, payment, receipt, and return loop.
4. Only then do purchasing, inventory depth, reporting, vouchers, and administration proceed.

The detailed work packages, acceptance criteria, and estimates are in
[`FULL-POS-COMPLETION-PLAN.md`](FULL-POS-COMPLETION-PLAN.md). The audit gates and evidence rules
are in [`AUDIT-REVIEW-OBJECTIVES.md`](AUDIT-REVIEW-OBJECTIVES.md). The report/voucher inventory is
in [`REPORT-VOUCHER-CATALOG.md`](REPORT-VOUCHER-CATALOG.md).

---

*Provenance: produced 2026-11-08 from direct repository inspection at commit `ba38f97` plus the
uncommitted Phase 2b search work. Legacy inventory counts were computed from
`J:\Project 1\FusionPOS` (165 unique report class names, 62 voucher files, 213 primary UI files).
Build and unit-test results were executed locally on 2026-11-08. This document must be re-issued
after WP0 commits the working tree and after any change to the findings above.*
