# MMNext POS — Report & Voucher Catalog

**Purpose:** Enumerate every legacy report and voucher template, assign a delivery tier, and track
its replacement status. This is the scope of record for WP6 (reports) and WP7 (vouchers).

**Source:** `J:\Project 1\FusionPOS` — 165 unique `rpt*` class names (310 files because of duplicate
source trees) and 62 files in `PrintVoucher/`. The union is **166 unique templates** because
`rpWarehouseAdjustVoucherSlip` exists only in the voucher folder.

**Status legend:** `Verified` · `Implemented—needs QA` · `Partial` · `Placeholder` · `Missing`
· `Deferred`

**Tier legend**

| Tier | Meaning | Release |
|---|---|---|
| **T1** | Required to operate a store: sale/purchase/stock/payment documents and core financial reports | R1 |
| **T2** | Required for complete single-store management: analysis, history, statements, variants | R2 |
| **T3** | Parity/niche: Starman, live sale, FOC, extra charge, price-trend, warehouse variants | R3 |

**Delivery rule:** a template is `Verified` only when a data-bearing PDF/print sample, a parameter
test, and a reconciliation to SQL are attached to the gate evidence. A class name alone is
`Missing`.

---

## 1. Summary

| Category | Templates | T1 | T2 | T3 |
|---|---|---|---|---|
| Barcode and labels | 11 | 4 | 7 | 0 |
| Sales and sale analysis | 39 | 7 | 23 | 9 |
| Purchasing and payables | 30 | 6 | 21 | 3 |
| Inventory and stock | 43 | 5 | 31 | 7 |
| Customers and receivables | 16 | 3 | 12 | 1 |
| Financial and income/expense | 14 | 2 | 10 | 2 |
| Starman | 11 | 0 | 0 | 11 |
| Base class | 1 | — | — | — |
| **Total** | **165** | **27** | **104** | **33** |

Current replacement coverage: **12 concrete report classes**, each a single-layout approximation.
All other templates are `Missing`. See section 8 for the cross-reference.

---

## 2. Barcode and labels (11)

| Template | Purpose | Tier | Status / target |
|---|---|---|---|
| `rptBarcode` | Generic barcode label | T1 | **Partial** — `BarcodeLabelsReport` |
| `rptBarcode30x20` | 30×20 mm label | T2 | Missing — WP4/WP7 |
| `rptBarcode30x20_3Col` | 30×20 mm, 3 columns | T2 | Missing — WP4/WP7 |
| `rptBarcode30x20_3Col_Nippon` | Nippon 3-column variant | T3 | Missing — WP7 |
| `rptBarcode40x20` | 40×20 mm label | T2 | Missing — WP7 |
| `rptBarcode40x30` | 40×30 mm label | T1 | Missing — WP4/WP7 |
| `rptBarcode40x30_2Col` | 40×30 mm, 2 columns | T2 | Missing — WP7 |
| `rptBarcode40x30_R` | 40×30 rotated | T3 | Missing — WP7 |
| `rptBarcode40x30X` | 40×30 extended | T3 | Missing — WP7 |
| `rptBarcode50x30` | 50×30 mm label | T1 | Missing — WP4/WP7 |
| `rptBarcode50x30_2Col` | 50×30 mm, 2 columns | T2 | Missing — WP7 |

---

## 3. Sales and sale analysis (39)

| Template | Purpose | Tier | Status / target |
|---|---|---|---|
| `rptSaleReceipt` | Thermal sale receipt | T1 | **Partial** — `SaleReceiptReport` |
| `rptSaleVoucherA4` | A4 sale invoice | T1 | **Partial** — `SaleInvoiceReport` |
| `rptSaleVoucherA5` | A5 sale invoice | T2 | **Partial** — `SaleInvoiceReport` |
| `rptSaleVoucherSlip` | Slip sale receipt | T1 | **Partial** — `SaleReceiptReport` |
| `rptSaleDetailReport` | Sale detail register | T1 | **Partial** — `SaleHistoryReport` |
| `rptSaleDetailBySaleStaff` | Sales by staff detail | T2 | Missing — WP6 |
| `rptSaleByItem` | Sales by item | T1 | Missing — WP6 |
| `rptSaleItemByCustomer` | Item sales by customer | T2 | Missing — WP6 |
| `rptSaleItemReport` | Item sales summary | T2 | Missing — WP6 |
| `rptSalesDiscount` | Sales discount report | T1 | Missing — WP6 |
| `rptSalesTax` | Sales tax report | T1 | Missing — WP6 |
| `rptSpecialDiscountItem` | Special discount items | T3 | Missing — WP6 |
| `rptServiceChargeReport` | Service charge report | T3 | Missing — WP6 |
| `rptExtraChargeReport` | Extra charge report | T3 | Missing — WP6 |
| `rptFocSaleItem` | FOC sale items | T3 | Missing — WP6 |
| `rptNetSalesAmount` | Net sales amount | T2 | Missing — WP6 |
| `rptNetSalesAdvanced` | Advanced net sales | T2 | Missing — WP6 |
| `rptMonthlySalesTransaction` | Monthly sales transactions | T2 | Missing — WP6 |
| `rptMonthlySalesProfit` | Monthly sales profit | T2 | Missing — WP6 |
| `rptMonthlySaleProfitByProduct` | Monthly profit by product | T2 | Missing — WP6 |
| `rptMonthlySaleProfitDetail` | Monthly profit detail | T2 | Missing — WP6 |
| `rptMonthlySalesBySaleStaff` | Monthly sales by staff | T2 | Missing — WP6 |
| `rptTopSalesByCategory` | Top categories | T2 | Missing — WP6 |
| `rptTopSalesByCategoryTableView` | Top categories table view | T2 | Missing — WP6 |
| `rptTopSalesByCustomer` | Top customers | T2 | Missing — WP6 |
| `rptTopSalesByCustomerTableView` | Top customers table view | T2 | Missing — WP6 |
| `rptTopSalesByProduct` | Top products | T2 | Missing — WP6 |
| `rptTopSalesByProductTableView` | Top products table view | T2 | Missing — WP6 |
| `rptTopSalesByQty` | Top products by quantity | T2 | Missing — WP6 |
| `rptTopSalesByQtyTableView` | Top quantity table view | T2 | Missing — WP6 |
| `rptBottomSalesByProduct` | Bottom products | T3 | Missing — WP6 |
| `rptBottomSalesByProductTableView` | Bottom products table view | T3 | Missing — WP6 |
| `rptComparisonSalesBySaleStaff` | Staff comparison | T3 | Missing — WP6 |
| `rptComparisonSalesBySaleStaffTableView` | Staff comparison table view | T3 | Missing — WP6 |
| `rptLiveSaleSlip` | Live sale slip | T3 | Missing — WP9/WP7 |
| `rptLiveSaleVoucherA4` | Live sale A4 | T3 | Missing — WP9/WP7 |
| `rptLiveSaleVoucherA5` | Live sale A5 | T3 | Missing — WP9/WP7 |
| `rptSubSaleDetailSlip` | Sub-report sale detail slip | T2 | Missing — WP7 |
| `rptSubSaleDetailSlipSingleLine` | Single-line variant | T2 | Missing — WP7 |

---

## 4. Purchasing and payables (30)

| Template | Purpose | Tier | Status / target |
|---|---|---|---|
| `rptPurchaseVoucherA4` | A4 purchase invoice | T1 | **Partial** — `PurchaseInvoiceReport` |
| `rptPurchaseVoucherA5` | A5 purchase invoice | T2 | **Partial** — `PurchaseInvoiceReport` |
| `rptPurchaseVoucherSlip` | Slip purchase document | T1 | Missing — WP7 |
| `rptPurchaseDetailReport` | Purchase detail register | T1 | Missing — WP6 |
| `rptPurchaseItemReport` | Purchase by item | T1 | Missing — WP6 |
| `rptPurchaseItemBySupplier` | Item purchases by supplier | T2 | Missing — WP6 |
| `rptPurchaseDiscount` | Purchase discount | T2 | Missing — WP6 |
| `rptPurchaseExtraChargeReport` | Purchase extra charge | T3 | Missing — WP6 |
| `rptFocPurchaseItem` | FOC purchase items | T3 | Missing — WP6 |
| `rptNetPurchaseAmount` | Net purchase amount | T2 | Missing — WP6 |
| `rptMonthlyPurchaseTransaction` | Monthly purchases | T2 | Missing — WP6 |
| `rptProductBySupplier` | Products by supplier | T2 | Missing — WP6 |
| `rptProductCategroyBySupplier` | Product category by supplier | T2 | Missing — WP6 |
| `rptTopSupplier` | Top suppliers | T2 | Missing — WP6 |
| `rptTopSupplierTableView` | Top suppliers table view | T2 | Missing — WP6 |
| `rptPayable` | Payables balance | T1 | Missing — WP6 |
| `rptPayablePaymentHistory` | Payable payment history | T2 | Missing — WP6 |
| `RptSupAging` | Supplier ageing | T1 | Missing — WP6 |
| `rptSupplierOutstandA4` | Supplier outstanding A4 | T2 | **Partial** — `OutstandingReport` |
| `rptSupplierOutstandA5` | Supplier outstanding A5 | T2 | **Partial** — `OutstandingReport` |
| `rptSupplierOutstandVoucherSlip` | Supplier outstanding slip | T1 | **Partial** — `OutstandingReport` |
| `rptSupplierStatement` | Supplier statement | T2 | Missing — WP6 |
| `RptSupplierStatementOfAccount` | Supplier statement of account | T2 | Missing — WP6 |
| `rptSupplierPayment` | Supplier payment voucher | T1 | Missing — WP7 |
| `rptSupplierBankPayment` | Supplier bank payment | T2 | Missing — WP7 |
| `rptSubPurchaseDetailSlip` | Purchase detail slip | T2 | Missing — WP7 |
| `rptSubPurchaseDetailSlipSingleLine` | Single-line purchase slip | T2 | Missing — WP7 |
| `rptSubSupplierPaymentA4` | Supplier payment A4 | T2 | Missing — WP7 |
| `rptSubSupplierPaymentA5` | Supplier payment A5 | T2 | Missing — WP7 |
| `rptSubSupplierPaymentVoucherSlip` | Supplier payment slip | T1 | Missing — WP7 |

---

## 5. Inventory and stock (43)

| Template | Purpose | Tier | Status / target |
|---|---|---|---|
| `rptStockBalance` | Stock balance | T1 | **Partial** — `StockListReport` |
| `rptStockInOut` | Stock in/out | T1 | **Partial** — `StockMovementReport` |
| `rptStockLedger` | Stock ledger | T1 | **Partial** — `StockMovementReport` |
| `rptLowStockProduct` | Low stock | T1 | Missing — WP6 |
| `RptStockValuationReport` | Stock valuation | T1 | Missing — WP6 |
| `rptInventoryValuationByCategory` | Valuation by category | T2 | Missing — WP6 |
| `rptFinancialStockBalance` | Financial stock balance | T2 | Missing — WP6 |
| `rptProductByValuation` | Products by valuation | T2 | Missing — WP6 |
| `rptStockAdjust` | Stock adjustment report | T2 | Missing — WP6 |
| `rptStockAdjustVoucherA4` | Adjustment A4 | T1 | Missing — WP7 |
| `rptStockAdjustVoucherA5` | Adjustment A5 | T2 | Missing — WP7 |
| `rptStockAdjustVoucherSlip` | Adjustment slip | T1 | Missing — WP7 |
| `rptStockAssemblyVoucherA4` | Assembly A4 | T1 | Missing — WP7 |
| `rptStockAssemblyVoucherA5` | Assembly A5 | T2 | Missing — WP7 |
| `rptStockAssemblyVoucherSlip` | Assembly slip | T1 | Missing — WP7 |
| `rptStockReturnVoucherA4` | Stock return A4 | T2 | Missing — WP7 |
| `rptStockReturnVoucherA5` | Stock return A5 | T2 | Missing — WP7 |
| `rptStockReturnVoucherSlip` | Stock return slip | T2 | Missing — WP7 |
| `rptStockTransferVoucherA4` | Transfer A4 | T1 | Missing — WP7 |
| `rptStockTransferVoucherA5` | Transfer A5 | T2 | Missing — WP7 |
| `rptStockTransferVoucherSlip` | Transfer slip | T1 | Missing — WP7 |
| `rptStockTransferReceivedVoucherSlip` | Transfer received slip | T2 | Missing — WP7 |
| `rptWarehouseTransferVoucherSlip` | Warehouse transfer slip | T3 | Missing — WP10/WP7 |
| `rpWarehouseAdjustVoucherSlip` | Warehouse adjustment slip | T3 | Missing — WP10/WP7 |
| `rptStockDamaged` | Damaged stock | T2 | Missing — WP6 |
| `rptStockLost` | Lost stock | T2 | Missing — WP6 |
| `rptStockIssued` | Issued stock | T2 | Missing — WP6 |
| `rptStockReceived` | Received stock | T2 | Missing — WP6 |
| `rptStockPurPriceHistory` | Purchase price history | T2 | Missing — WP6 |
| `rptStockSalePriceChange` | Sale price change | T2 | Missing — WP6 |
| `rptStockSalePriceHistory` | Sale price history | T2 | Missing — WP6 |
| `rptRawProduct` | Raw product list | T3 | Missing — WP6 |
| `rptFinishProduct` | Finished product list | T3 | Missing — WP6 |
| `rptProductPriceTrend` | Product price trend | T3 | Missing — WP6 |
| `rptSalePriceVoucherSlip` | Sale price voucher | T3 | Missing — WP7 |
| `rptSubSalePriceDetailSlip` | Sale price detail slip | T3 | Missing — WP7 |
| `rptSubSalePriceReceivedDetailSlip` | Sale price received slip | T3 | Missing — WP7 |
| `rptSubStockAdjustDetailSlip` | Adjustment detail slip | T2 | Missing — WP7 |
| `rptSubStockAssemblyDetailSlip` | Assembly detail slip | T2 | Missing — WP7 |
| `rptSubStockTransferDetailSlip` | Transfer detail slip | T2 | Missing — WP7 |
| `rptSubStockTransferReceivedDetailSlip` | Transfer received detail slip | T2 | Missing — WP7 |
| `rptWarehouseStockAdjust` | Warehouse adjustment | T3 | Missing — WP10 |
| `rptWarehouseStockBalance` | Warehouse balance | T3 | Missing — WP10 |
| `rptWarehouseStockInOut` | Warehouse in/out | T3 | Missing — WP10 |

*(The warehouse rows are counted in this section; the section total includes them.)*

---

## 6. Customers and receivables (16)

| Template | Purpose | Tier | Status / target |
|---|---|---|---|
| `RptCustAging` | Customer ageing | T1 | **Partial** — `CustomerAgeingReport` |
| `rptReceivable` | Receivables balance | T1 | Missing — WP6 |
| `rptReceivablePaymentHistory` | Receivable payment history | T2 | Missing — WP6 |
| `rptCustomerOutstandA4` | Customer outstanding A4 | T2 | **Partial** — `OutstandingReport` |
| `rptCustomerOutstandA5` | Customer outstanding A5 | T2 | **Partial** — `OutstandingReport` |
| `rptCustomerOutstandVoucherSlip` | Customer outstanding slip | T1 | **Partial** — `OutstandingReport` |
| `RptCustomerStatement` | Customer statement | T2 | Missing — WP6 |
| `RptCustomerStatementOfAccount` | Statement of account | T2 | Missing — WP6 |
| `rptCustomerPayment` | Customer payment voucher | T1 | Missing — WP7 |
| `RptCustomerPaymentReceipt` | Payment receipt | T1 | Missing — WP7 |
| `rptCustomerBankPayment` | Bank payment | T2 | Missing — WP7 |
| `rptCustomerAdvancedDetail` | Customer advance detail | T2 | Missing — WP6 |
| `rptCustomerAdvancedVoucherSlip` | Customer advance slip | T2 | Missing — WP7 |
| `rptSubCustomerPaymentA4` | Sub payment A4 | T2 | Missing — WP7 |
| `rptSubCustomerPaymentA5` | Sub payment A5 | T2 | Missing — WP7 |
| `rptSubCustomerPaymentSlip` | Sub payment slip | T1 | Missing — WP7 |

---

## 7. Financial and income/expense (14)

| Template | Purpose | Tier | Status / target |
|---|---|---|---|
| `rptProfitAndLoss` | Profit & loss | T1 | **Partial** — `ProfitLossReport` |
| `rptCashFlow` | Cash flow | T1 | **Partial** — `CashFlowReport` |
| `RptDailyPL` | Daily P&L | T2 | **Partial** — `DailySaleSummaryReport` (approximation) |
| `rptIncomeExpenseByCategory` | Income/expense by category | T2 | Missing — WP6 |
| `rptIncomeExpenseByCategoryTableView` | Category table view | T2 | Missing — WP6 |
| `rptIncomeExpenseByDate` | Income/expense by date | T2 | Missing — WP6 |
| `rptIncomeExpenseByType` | Income/expense by type | T2 | Missing — WP6 |
| `rptIncomeExpenseDetail` | Income/expense detail | T2 | Missing — WP6 |
| `rptComparisonOfIncomeExpense` | Income vs expense | T2 | Missing — WP6 |
| `rptMonthlyIncome` | Monthly income | T2 | Missing — WP6 |
| `rptMonthlyExpense` | Monthly expense | T2 | Missing — WP6 |
| `rptSubExpenseVoucherA4` | Expense voucher A4 | T2 | Missing — WP7 |
| `rptSubExpenseVoucherA5` | Expense voucher A5 | T2 | Missing — WP7 |
| `rptSubExpenseVoucherSlip` | Expense voucher slip | T2 | Missing — WP7 |

---

## 8. Starman (11) — all T3

| Template | Purpose | Status / target |
|---|---|---|
| `rptStarCashFlow` | Star cash flow | Missing — WP10 |
| `rptStarIncomeExpenseByDate` | Star income/expense | Missing — WP10 |
| `rptStarNetPurchaseReport` | Star net purchase | Missing — WP10 |
| `rptStarNetSaleReport` | Star net sale | Missing — WP10 |
| `rptStarOutstandingCustomer` | Star customer outstanding | Missing — WP10 |
| `rptStarOutstandingSupplier` | Star supplier outstanding | Missing — WP10 |
| `rptStarProfitAndLoss` | Star P&L | Missing — WP10 |
| `rptStarPurchaseItemReport` | Star purchase items | Missing — WP10 |
| `rptStarSaleItemReport` | Star sale items | Missing — WP10 |
| `rptStarStockBalance` | Star stock balance | Missing — WP10 |
| `rptStarStockReorder` | Star reorder | Missing — WP10 |

---

## 9. Base class (1)

| Template | Purpose | Status |
|---|---|---|
| `rptReportBase` | Legacy report base class | Not a deliverable; equivalent is `BaseReport` |

---

## 10. Voucher templates (62)

Vouchers are listed separately because many share a class name with a report template. A voucher is
delivered only when the print/preview path is wired, the paper size is honored, and a sample is
attached.

### 10.1 Sale and live sale (6)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptSaleVoucherA4` | T1 | **Partial** — `SaleInvoiceReport` |
| `rptSaleVoucherA5` | T1 | **Partial** — `SaleInvoiceReport` |
| `rptSaleVoucherSlip` | T1 | **Partial** — `SaleReceiptReport` |
| `rptLiveSaleSlip` | T3 | Missing — WP9 |
| `rptLiveSaleVoucherA4` | T3 | Missing — WP9 |
| `rptLiveSaleVoucherA5` | T3 | Missing — WP9 |

### 10.2 Purchase (3)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptPurchaseVoucherA4` | T1 | **Partial** — `PurchaseInvoiceReport` |
| `rptPurchaseVoucherA5` | T2 | **Partial** — `PurchaseInvoiceReport` |
| `rptPurchaseVoucherSlip` | T1 | Missing — WP7 |

### 10.3 Stock adjustment, assembly, return, transfer (15)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptStockAdjustVoucherA4` | T1 | Missing — WP7 |
| `rptStockAdjustVoucherA5` | T2 | Missing — WP7 |
| `rptStockAdjustVoucherSlip` | T1 | Missing — WP7 |
| `rptStockAssemblyVoucherA4` | T1 | Missing — WP7 |
| `rptStockAssemblyVoucherA5` | T2 | Missing — WP7 |
| `rptStockAssemblyVoucherSlip` | T1 | Missing — WP7 |
| `rptStockReturnVoucherA4` | T2 | Missing — WP7 |
| `rptStockReturnVoucherA5` | T2 | Missing — WP7 |
| `rptStockReturnVoucherSlip` | T2 | Missing — WP7 |
| `rptStockTransferVoucherA4` | T1 | Missing — WP7 |
| `rptStockTransferVoucherA5` | T2 | Missing — WP7 |
| `rptStockTransferVoucherSlip` | T1 | Missing — WP7 |
| `rptStockTransferReceivedVoucherSlip` | T2 | Missing — WP7 |
| `rptWarehouseTransferVoucherSlip` | T3 | Missing — WP10 |
| `rpWarehouseAdjustVoucherSlip` | T3 | Missing — WP10 |

### 10.4 Customer receivables (7)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptCustomerOutstandA4` | T2 | **Partial** — `OutstandingReport` |
| `rptCustomerOutstandA5` | T2 | **Partial** — `OutstandingReport` |
| `rptCustomerOutstandVoucherSlip` | T1 | **Partial** — `OutstandingReport` |
| `rptCustomerAdvancedVoucherSlip` | T2 | Missing — WP7 |
| `rptSubCustomerPaymentA4` | T2 | Missing — WP7 |
| `rptSubCustomerPaymentA5` | T2 | Missing — WP7 |
| `rptSubCustomerPaymentSlip` | T1 | Missing — WP7 |

### 10.5 Supplier payables (7)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptSupplierOutstandA4` | T2 | **Partial** — `OutstandingReport` |
| `rptSupplierOutstandA5` | T2 | **Partial** — `OutstandingReport` |
| `rptSupplierOutstandVoucherSlip` | T1 | **Partial** — `OutstandingReport` |
| `rptSubSupplierPaymentA4` | T2 | Missing — WP7 |
| `rptSubSupplierPaymentA5` | T2 | Missing — WP7 |
| `rptSubSupplierPaymentVoucherSlip` | T1 | Missing — WP7 |
| `rptSupplierPayment` | T1 | Missing — WP7 |

*(Supplier bank payment is a report template, not in the 62 voucher files; see section 4.)*

### 10.6 Expense (3)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptSubExpenseVoucherA4` | T2 | Missing — WP7 |
| `rptSubExpenseVoucherA5` | T2 | Missing — WP7 |
| `rptSubExpenseVoucherSlip` | T2 | Missing — WP7 |

### 10.7 Detail slips and sale-price vouchers (10)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptSubSaleDetailSlip` | T2 | Missing — WP7 |
| `rptSubSaleDetailSlipSingleLine` | T2 | Missing — WP7 |
| `rptSubPurchaseDetailSlip` | T2 | Missing — WP7 |
| `rptSubPurchaseDetailSlipSingleLine` | T2 | Missing — WP7 |
| `rptSubStockAdjustDetailSlip` | T2 | Missing — WP7 |
| `rptSubStockAssemblyDetailSlip` | T2 | Missing — WP7 |
| `rptSubStockTransferDetailSlip` | T2 | Missing — WP7 |
| `rptSubStockTransferReceivedDetailSlip` | T2 | Missing — WP7 |
| `rptSubSalePriceDetailSlip` | T3 | Missing — WP7 |
| `rptSubSalePriceReceivedDetailSlip` | T3 | Missing — WP7 |
| `rptSalePriceVoucherSlip` | T3 | Missing — WP7 |

### 10.8 Barcode labels (11)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptBarcode` | T1 | **Partial** — `BarcodeLabelsReport` |
| `rptBarcode30x20` | T2 | Missing — WP7 |
| `rptBarcode30x20_3Col` | T2 | Missing — WP7 |
| `rptBarcode30x20_3Col_Nippon` | T3 | Missing — WP7 |
| `rptBarcode40x20` | T2 | Missing — WP7 |
| `rptBarcode40x30` | T1 | Missing — WP7 |
| `rptBarcode40x30_2Col` | T2 | Missing — WP7 |
| `rptBarcode40x30_R` | T3 | Missing — WP7 |
| `rptBarcode40x30X` | T3 | Missing — WP7 |
| `rptBarcode50x30` | T1 | Missing — WP7 |
| `rptBarcode50x30_2Col` | T2 | Missing — WP7 |

---

## 11. Existing new report classes → legacy mapping

| New class | Closest legacy template(s) | Status | Known gaps |
|---|---|---|---|
| `SaleReceiptReport` | `rptSaleReceipt`, `rptSaleVoucherSlip` | Partial | Single layout; no printer settings; no reprint mark |
| `SaleInvoiceReport` | `rptSaleVoucherA4`, `rptSaleVoucherA5` | Partial | No A5 variant; header/logo/terms incomplete |
| `PurchaseInvoiceReport` | `rptPurchaseVoucherA4`, `rptPurchaseVoucherA5` | Partial | No slip; no A5 variant |
| `SaleHistoryReport` | `rptSaleDetailReport`, `rptSaleDetailBySaleStaff` | Partial | Filter/columns may differ; no staff grouping |
| `DailySaleSummaryReport` | `rptDailyPL` (approximation) | Partial | Not a P&L; no cost/expense side |
| `StockListReport` | `rptStockBalance` | Partial | No valuation/category pivot |
| `StockMovementReport` | `rptStockInOut`, `rptStockLedger` | Partial | No ledger running balance |
| `BarcodeLabelsReport` | `rptBarcode` family | Partial | One layout only; no size variants |
| `CustomerAgeingReport` | `RptCustAging` | Partial | No drill-down; bucket logic must be verified |
| `OutstandingReport` | `rptCustomerOutstand*`, `rptSupplierOutstand*` | Partial | A4/A5/slip variants not distinct |
| `ProfitLossReport` | `rptProfitAndLoss` | Partial | Cost/expense completeness unverified |
| `CashFlowReport` | `rptCashFlow` | Partial | Category mapping unverified |

**No new class covers the remaining 153 legacy report templates.** WP6 must build a registry and
deliver T1 first.

---

## 12. Delivery checklists

### Report delivery checklist (per template)

- [ ] Registry entry with code, name, parameters, and default sort.
- [ ] Real data source; no dynamic placeholder.
- [ ] Parameter form (date range, location, customer/supplier/product as applicable).
- [ ] Preview, print, PDF, Excel.
- [ ] Company header/logo/footer.
- [ ] Golden sample + SQL reconciliation attached.
- [ ] Menu seeded and permission-mapped.
- [ ] Status changed to `Verified` with evidence path.

### Voucher delivery checklist (per template)

- [ ] Paper size and margins honored (thermal/A4/A5).
- [ ] Header: company, logo, document title, number, date.
- [ ] Party: customer/supplier name, address, phone, tax id.
- [ ] Lines: code, description, qty, unit, price, discount, tax, line total.
- [ ] Totals: subtotal, discount, tax, net, paid, change/balance.
- [ ] Footer: terms, signature, page number, reprint mark.
- [ ] Print preview and direct print.
- [ ] Reprint logs `PrintCount`, `IsReprint`, user, timestamp.
- [ ] Sample PDF attached to the gate evidence.

---

## 13. Tier delivery sequence

| Release | Reports | Vouchers | Exit evidence |
|---|---|---|---|
| **R1** | 27 T1 templates (sections 2–7) | 15 T1 vouchers | 100% data-bearing samples + SQL reconciliation |
| **R2** | 104 T2 templates | 35 T2 vouchers | 100% smoke + 20% deep reconciliation |
| **R3** | 33 T3 + remaining | 12 T3 + remaining | 10% sample + approved deferrals |

The exact T1 count is a planning baseline; if the product owner moves a template between tiers, the
change must be recorded here and in the WP6/WP7 estimate.

---

*Provenance: generated 2026-11-08 from the file inventory of `J:\Project 1\FusionPOS` (165 unique
`rpt*` class names, 62 `PrintVoucher` files, union 166). Status reflects the MMNext POS audit of the
same date. A template is not `Verified` until the checklist evidence is attached.*
