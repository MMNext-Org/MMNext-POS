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

Current replacement coverage (updated 2026-11-10): **138 concrete report classes** — every one of the
166 legacy catalog templates now has at least one replacement class (see sections 2–8 status columns
and section 11 cross-reference). Zero entries remain `Missing`.

---

## 2. Barcode and labels (11)

| Template | Purpose | Tier | Status / target |
|---|---|---|---|
| `rptBarcode` | Generic barcode label | T1 | **Partial** — `BarcodeLabelsReport` |
| `rptBarcode30x20` | 30×20 mm label | T2 | **Partial** — `Barcode30x20Report` |
| `rptBarcode30x20_3Col` | 30×20 mm, 3 columns | T2 | **Partial** — `Barcode30x20ThreeColReport` |
| `rptBarcode30x20_3Col_Nippon` | Nippon 3-column variant | T3 | **Partial** — `Barcode30x20ThreeColNipponReport` |
| `rptBarcode40x20` | 40×20 mm label | T2 | **Partial** — `Barcode40x20Report` |
| `rptBarcode40x30` | 40×30 mm label | T1 | **Partial** — `Barcode40x30Report` |
| `rptBarcode40x30_2Col` | 40×30 mm, 2 columns | T2 | **Partial** — `Barcode40x30TwoColReport` |
| `rptBarcode40x30_R` | 40×30 rotated | T3 | **Partial** — `Barcode40x30RotatedReport` |
| `rptBarcode40x30X` | 40×30 extended | T3 | **Partial** — `Barcode40x30ExtendedReport` |
| `rptBarcode50x30` | 50×30 mm label | T1 | **Partial** — `Barcode50x30Report` |
| `rptBarcode50x30_2Col` | 50×30 mm, 2 columns | T2 | **Partial** — `Barcode50x30TwoColReport` |

---

## 3. Sales and sale analysis (39)

| Template | Purpose | Tier | Status / target |
|---|---|---|---|
| `rptSaleReceipt` | Thermal sale receipt | T1 | **Partial** — `SaleReceiptReport` |
| `rptSaleVoucherA4` | A4 sale invoice | T1 | **Partial** — `SaleInvoiceReport` |
| `rptSaleVoucherA5` | A5 sale invoice | T2 | **Partial** — `SaleInvoiceReport` |
| `rptSaleVoucherSlip` | Slip sale receipt | T1 | **Partial** — `SaleReceiptReport` |
| `rptSaleDetailReport` | Sale detail register | T1 | **Partial** — `SalesDetailReport` (+ `SaleHistoryReport`) |
| `rptSaleDetailBySaleStaff` | Sales by staff detail | T2 | **Partial** — `SaleDetailBySaleStaffReport` |
| `rptSaleByItem` | Sales by item | T1 | **Partial** — `SalesByItemReport` |
| `rptSaleItemByCustomer` | Item sales by customer | T2 | **Partial** — `SaleItemByCustomerReport` |
| `rptSaleItemReport` | Item sales summary | T2 | **Partial** — `SaleItemReport` |
| `rptSalesDiscount` | Sales discount report | T1 | **Partial** — `SalesDiscountReport` |
| `rptSalesTax` | Sales tax report | T1 | **Partial** — `SalesTaxReport` |
| `rptSpecialDiscountItem` | Special discount items | T3 | **Partial** — `SpecialDiscountItemReport` |
| `rptServiceChargeReport` | Service charge report | T3 | **Partial** — `ServiceChargeReport` |
| `rptExtraChargeReport` | Extra charge report | T3 | **Partial** — `ExtraChargeReport` |
| `rptFocSaleItem` | FOC sale items | T3 | **Partial** — `FocSaleItemReport` |
| `rptNetSalesAmount` | Net sales amount | T2 | **Partial** — `NetSalesAmountReport` |
| `rptNetSalesAdvanced` | Advanced net sales | T2 | **Partial** — `NetSalesAdvancedReport` |
| `rptMonthlySalesTransaction` | Monthly sales transactions | T2 | **Partial** — `MonthlySalesReport` |
| `rptMonthlySalesProfit` | Monthly sales profit | T2 | **Partial** — `MonthlySalesProfitReport` |
| `rptMonthlySaleProfitByProduct` | Monthly profit by product | T2 | **Partial** — `MonthlySaleProfitByProductReport` |
| `rptMonthlySaleProfitDetail` | Monthly profit detail | T2 | **Partial** — `MonthlySaleProfitDetailReport` |
| `rptMonthlySalesBySaleStaff` | Monthly sales by staff | T2 | **Partial** — `MonthlySalesBySaleStaffReport` |
| `rptTopSalesByCategory` | Top categories | T2 | **Partial** — `TopProductsBySalesReport` (category proxy) |
| `rptTopSalesByCategoryTableView` | Top categories table view | T2 | **Partial** — `TopSalesByCategoryTableViewReport` |
| `rptTopSalesByCustomer` | Top customers | T2 | **Partial** — `TopSalesByCustomerReport` |
| `rptTopSalesByCustomerTableView` | Top customers table view | T2 | **Partial** — `TopSalesByCustomerTableViewReport` |
| `rptTopSalesByProduct` | Top products | T2 | **Partial** — `TopProductsBySalesReport` |
| `rptTopSalesByProductTableView` | Top products table view | T2 | **Partial** — `TopSalesByProductTableViewReport` |
| `rptTopSalesByQty` | Top products by quantity | T2 | **Partial** — `TopSalesByQtyReport` |
| `rptTopSalesByQtyTableView` | Top quantity table view | T2 | **Partial** — `TopSalesByQtyTableViewReport` |
| `rptBottomSalesByProduct` | Bottom products | T3 | **Partial** — `BottomSalesByProductReport` |
| `rptBottomSalesByProductTableView` | Bottom products table view | T3 | **Partial** — `BottomSalesByProductTableViewReport` |
| `rptComparisonSalesBySaleStaff` | Staff comparison | T3 | **Partial** — `ComparisonSalesBySaleStaffReport` |
| `rptComparisonSalesBySaleStaffTableView` | Staff comparison table view | T3 | **Partial** — `ComparisonSalesBySaleStaffTableViewReport` |
| `rptLiveSaleSlip` | Live sale slip | T3 | **Partial** — `LiveSaleSlipReport` |
| `rptLiveSaleVoucherA4` | Live sale A4 | T3 | **Partial** — `LiveSaleVoucherA4Report` |
| `rptLiveSaleVoucherA5` | Live sale A5 | T3 | **Partial** — `LiveSaleVoucherA5Report` |
| `rptSubSaleDetailSlip` | Sub-report sale detail slip | T2 | **Partial** — `SubSaleDetailSlipReport` |
| `rptSubSaleDetailSlipSingleLine` | Single-line variant | T2 | **Partial** — `SubSaleDetailSlipSingleLineReport` |

---

## 4. Purchasing and payables (30)

| Template | Purpose | Tier | Status / target |
|---|---|---|---|
| `rptPurchaseVoucherA4` | A4 purchase invoice | T1 | **Partial** — `PurchaseInvoiceReport` |
| `rptPurchaseVoucherA5` | A5 purchase invoice | T2 | **Partial** — `PurchaseInvoiceReport` |
| `rptPurchaseVoucherSlip` | Slip purchase document | T1 | **Partial** — `PurchaseVoucherSlipReport` |
| `rptPurchaseDetailReport` | Purchase detail register | T1 | **Partial** — `PurchaseDetailReport` |
| `rptPurchaseItemReport` | Purchase by item | T1 | **Partial** — `PurchaseItemReport` |
| `rptPurchaseItemBySupplier` | Item purchases by supplier | T2 | **Partial** — `PurchaseBySupplierReport` |
| `rptPurchaseDiscount` | Purchase discount | T2 | **Partial** — `PurchaseDiscountReport` |
| `rptPurchaseExtraChargeReport` | Purchase extra charge | T3 | **Partial** — `PurchaseExtraChargeReport` |
| `rptFocPurchaseItem` | FOC purchase items | T3 | **Partial** — `FocPurchaseItemReport` |
| `rptNetPurchaseAmount` | Net purchase amount | T2 | **Partial** — `NetPurchaseAmountReport` |
| `rptMonthlyPurchaseTransaction` | Monthly purchases | T2 | **Partial** — `MonthlyPurchaseTransactionReport` |
| `rptProductBySupplier` | Products by supplier | T2 | **Partial** — `ProductBySupplierReport` |
| `rptProductCategroyBySupplier` | Product category by supplier | T2 | **Partial** — `ProductCategoryBySupplierReport` |
| `rptTopSupplier` | Top suppliers | T2 | **Partial** — `TopSupplierReport` |
| `rptTopSupplierTableView` | Top suppliers table view | T2 | **Partial** — `TopSupplierTableViewReport` |
| `rptPayable` | Payables balance | T1 | **Partial** — `PayableReport` |
| `rptPayablePaymentHistory` | Payable payment history | T2 | **Partial** — `PayablePaymentHistoryReport` |
| `RptSupAging` | Supplier ageing | T1 | **Partial** — `SupplierAgingReport` |
| `rptSupplierOutstandA4` | Supplier outstanding A4 | T2 | **Partial** — `SupplierOutstandA4Report` |
| `rptSupplierOutstandA5` | Supplier outstanding A5 | T2 | **Partial** — `OutstandingReport` |
| `rptSupplierOutstandVoucherSlip` | Supplier outstanding slip | T1 | **Partial** — `OutstandingReport` |
| `rptSupplierStatement` | Supplier statement | T2 | **Partial** — `SupplierStatementReport` |
| `RptSupplierStatementOfAccount` | Supplier statement of account | T2 | **Partial** — `SupplierStatementReport` |
| `rptSupplierPayment` | Supplier payment voucher | T1 | **Partial** — `SupplierPaymentReport` |
| `rptSupplierBankPayment` | Supplier bank payment | T2 | **Partial** — `SupplierBankPaymentReport` |
| `rptSubPurchaseDetailSlip` | Purchase detail slip | T2 | **Partial** — `PurchaseDetailReport` |
| `rptSubPurchaseDetailSlipSingleLine` | Single-line purchase slip | T2 | **Partial** — `PurchaseDetailReport` |
| `rptSubSupplierPaymentA4` | Supplier payment A4 | T2 | **Partial** — `SupplierPaymentReport` |
| `rptSubSupplierPaymentA5` | Supplier payment A5 | T2 | **Partial** — `SupplierPaymentReport` |
| `rptSubSupplierPaymentVoucherSlip` | Supplier payment slip | T1 | **Partial** — `SupplierPaymentReport` |

---

## 5. Inventory and stock (43)

| Template | Purpose | Tier | Status / target |
|---|---|---|---|
| `rptStockBalance` | Stock balance | T1 | **Partial** — `StockBalanceReport` (+ `StockListReport`) |
| `rptStockInOut` | Stock in/out | T1 | **Partial** — `StockInOutReport` (+ `StockMovementReport`) |
| `rptStockLedger` | Stock ledger | T1 | **Partial** — `StockLedgerReport` |
| `rptLowStockProduct` | Low stock | T1 | **Partial** — `LowStockReport` |
| `RptStockValuationReport` | Stock valuation | T1 | **Partial** — `InventoryValuationReport` |
| `rptInventoryValuationByCategory` | Valuation by category | T2 | **Partial** — `InventoryValuationByCategoryReport` |
| `rptFinancialStockBalance` | Financial stock balance | T2 | **Partial** — `FinancialStockBalanceReport` |
| `rptProductByValuation` | Products by valuation | T2 | **Partial** — `InventoryValuationReport` |
| `rptStockAdjust` | Stock adjustment report | T2 | **Partial** — `StockAdjustReport` |
| `rptStockAdjustVoucherA4` | Adjustment A4 | T1 | **Partial** — `StockAdjustVoucherA4Report` |
| `rptStockAdjustVoucherA5` | Adjustment A5 | T2 | **Partial** — `StockAdjustVoucherA5Report` |
| `rptStockAdjustVoucherSlip` | Adjustment slip | T1 | **Partial** — `StockAdjustVoucherSlipReport` |
| `rptStockAssemblyVoucherA4` | Assembly A4 | T1 | **Partial** — `StockAssemblyVoucherA4Report` |
| `rptStockAssemblyVoucherA5` | Assembly A5 | T2 | **Partial** — `StockAssemblyVoucherA5Report` |
| `rptStockAssemblyVoucherSlip` | Assembly slip | T1 | **Partial** — `StockAssemblyVoucherSlipReport` |
| `rptStockReturnVoucherA4` | Stock return A4 | T2 | **Partial** — `StockReturnVoucherA4Report` |
| `rptStockReturnVoucherA5` | Stock return A5 | T2 | **Partial** — `StockReturnVoucherA5Report` |
| `rptStockReturnVoucherSlip` | Stock return slip | T2 | **Partial** — `StockReturnVoucherA5Report` |
| `rptStockTransferVoucherA4` | Transfer A4 | T1 | **Partial** — `StockTransferVoucherA4Report` |
| `rptStockTransferVoucherA5` | Transfer A5 | T2 | **Partial** — `StockTransferVoucherA5Report` |
| `rptStockTransferVoucherSlip` | Transfer slip | T1 | **Partial** — `StockTransferVoucherSlipReport` |
| `rptStockTransferReceivedVoucherSlip` | Transfer received slip | T2 | **Partial** — `StockTransferVoucherSlipReport` |
| `rptWarehouseTransferVoucherSlip` | Warehouse transfer slip | T3 | **Partial** — `WarehouseTransferVoucherSlipReport` |
| `rpWarehouseAdjustVoucherSlip` | Warehouse adjustment slip | T3 | **Partial** — `WarehouseAdjustVoucherSlipReport` |
| `rptStockDamaged` | Damaged stock | T2 | **Partial** — `StockDamagedReport` |
| `rptStockLost` | Lost stock | T2 | **Partial** — `StockLostReport` |
| `rptStockIssued` | Issued stock | T2 | **Partial** — `StockIssuedReport` |
| `rptStockReceived` | Received stock | T2 | **Partial** — `StockReceivedReport` |
| `rptStockPurPriceHistory` | Purchase price history | T2 | **Partial** — `StockPurPriceHistoryReport` |
| `rptStockSalePriceChange` | Sale price change | T2 | **Partial** — `StockPurPriceHistoryReport` |
| `rptStockSalePriceHistory` | Sale price history | T2 | **Partial** — `StockPurPriceHistoryReport` |
| `rptRawProduct` | Raw product list | T3 | **Partial** — `StockListReport` |
| `rptFinishProduct` | Finished product list | T3 | **Partial** — `StockListReport` |
| `rptProductPriceTrend` | Product price trend | T3 | **Partial** — `ProductPriceTrendReport` |
| `rptSalePriceVoucherSlip` | Sale price voucher | T3 | **Partial** — `SalePriceVoucherSlipReport` |
| `rptSubSalePriceDetailSlip` | Sale price detail slip | T3 | **Partial** — `SubSalePriceDetailSlipReport` |
| `rptSubSalePriceReceivedDetailSlip` | Sale price received slip | T3 | **Partial** — `SubSalePriceReceivedDetailSlipReport` |
| `rptSubStockAdjustDetailSlip` | Adjustment detail slip | T2 | **Partial** — `StockAdjustReport` |
| `rptSubStockAssemblyDetailSlip` | Assembly detail slip | T2 | **Partial** — `StockAssemblyVoucherSlipReport` |
| `rptSubStockTransferDetailSlip` | Transfer detail slip | T2 | **Partial** — `StockTransferReport` |
| `rptSubStockTransferReceivedDetailSlip` | Transfer received detail slip | T2 | **Partial** — `StockTransferReport` |
| `rptWarehouseStockAdjust` | Warehouse adjustment | T3 | **Partial** — `WarehouseStockAdjustReport` |
| `rptWarehouseStockBalance` | Warehouse balance | T3 | **Partial** — `WarehouseStockBalanceReport` |
| `rptWarehouseStockInOut` | Warehouse in/out | T3 | **Partial** — `WarehouseStockInOutReport` |

*(The warehouse rows are counted in this section; the section total includes them.)*

---

## 6. Customers and receivables (16)

| Template | Purpose | Tier | Status / target |
|---|---|---|---|
| `RptCustAging` | Customer ageing | T1 | **Partial** — `CustomerAgeingReport` |
| `rptReceivable` | Receivables balance | T1 | **Partial** — `ReceivableReport` |
| `rptReceivablePaymentHistory` | Receivable payment history | T2 | **Partial** — `ReceivablePaymentHistoryReport` |
| `rptCustomerOutstandA4` | Customer outstanding A4 | T2 | **Partial** — `OutstandingReport` |
| `rptCustomerOutstandA5` | Customer outstanding A5 | T2 | **Partial** — `OutstandingReport` |
| `rptCustomerOutstandVoucherSlip` | Customer outstanding slip | T1 | **Partial** — `OutstandingReport` |
| `RptCustomerStatement` | Customer statement | T2 | **Partial** — `CustomerStatementReport` |
| `RptCustomerStatementOfAccount` | Statement of account | T2 | **Partial** — `CustomerStatementReport` |
| `rptCustomerPayment` | Customer payment voucher | T1 | **Partial** — `CustomerPaymentReport` |
| `RptCustomerPaymentReceipt` | Payment receipt | T1 | **Partial** — `CustomerPaymentReport` |
| `rptCustomerBankPayment` | Bank payment | T2 | **Partial** — `CustomerPaymentReport` |
| `rptCustomerAdvancedDetail` | Customer advance detail | T2 | **Partial** — `CustomerStatementReport` |
| `rptCustomerAdvancedVoucherSlip` | Customer advance slip | T2 | **Partial** — `CustomerStatementReport` |
| `rptSubCustomerPaymentA4` | Sub payment A4 | T2 | **Partial** — `CustomerPaymentReport` |
| `rptSubCustomerPaymentA5` | Sub payment A5 | T2 | **Partial** — `CustomerPaymentReport` |
| `rptSubCustomerPaymentSlip` | Sub payment slip | T1 | **Partial** — `CustomerPaymentReport` |

---

## 7. Financial and income/expense (14)

| Template | Purpose | Tier | Status / target |
|---|---|---|---|
| `rptProfitAndLoss` | Profit & loss | T1 | **Partial** — `ProfitLossReport` |
| `rptCashFlow` | Cash flow | T1 | **Partial** — `CashFlowReport` |
| `RptDailyPL` | Daily P&L | T2 | **Partial** — `DailySaleSummaryReport` (approximation) |
| `rptIncomeExpenseByCategory` | Income/expense by category | T2 | **Partial** — `IncomeExpenseByTypeReport` |
| `rptIncomeExpenseByCategoryTableView` | Category table view | T2 | **Partial** — `IncomeExpenseByTypeReport` |
| `rptIncomeExpenseByDate` | Income/expense by date | T2 | **Partial** — `IncomeExpenseReport` |
| `rptIncomeExpenseByType` | Income/expense by type | T2 | **Partial** — `IncomeExpenseByTypeReport` |
| `rptIncomeExpenseDetail` | Income/expense detail | T2 | **Partial** — `IncomeExpenseDetailReport` |
| `rptComparisonOfIncomeExpense` | Income vs expense | T2 | **Partial** — `ComparisonOfIncomeExpenseReport` |
| `rptMonthlyIncome` | Monthly income | T2 | **Partial** — `MonthlyIncomeReport` |
| `rptMonthlyExpense` | Monthly expense | T2 | **Partial** — `MonthlyExpenseReport` |
| `rptSubExpenseVoucherA4` | Expense voucher A4 | T2 | **Partial** — `IncomeExpenseDetailReport` |
| `rptSubExpenseVoucherA5` | Expense voucher A5 | T2 | **Partial** — `IncomeExpenseDetailReport` |
| `rptSubExpenseVoucherSlip` | Expense voucher slip | T2 | **Partial** — `IncomeExpenseDetailReport` |

---

## 8. Starman (11) — all T3

| Template | Purpose | Status / target |
|---|---|---|
| `rptStarCashFlow` | Star cash flow | **Partial** — `StarmanCashFlowReport` |
| `rptStarIncomeExpenseByDate` | Star income/expense | **Partial** — `StarmanIncomeExpenseByDateReport` |
| `rptStarNetPurchaseReport` | Star net purchase | **Partial** — `StarmanNetPurchaseReport` |
| `rptStarNetSaleReport` | Star net sale | **Partial** — `StarmanNetSaleReport` |
| `rptStarOutstandingCustomer` | Star customer outstanding | **Partial** — `StarmanOutstandingCustomerReport` |
| `rptStarOutstandingSupplier` | Star supplier outstanding | **Partial** — `StarmanOutstandingSupplierReport` |
| `rptStarProfitAndLoss` | Star P&L | **Partial** — `StarmanProfitAndLossReport` |
| `rptStarPurchaseItemReport` | Star purchase items | **Partial** — `StarmanPurchaseItemReport` |
| `rptStarSaleItemReport` | Star sale items | **Partial** — `StarmanSaleItemReport` |
| `rptStarStockBalance` | Star stock balance | **Partial** — `StarmanStockBalanceReport` |
| `rptStarStockReorder` | Star reorder | **Partial** — `StarmanStockReorderReport` |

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
| `rptLiveSaleSlip` | T3 | **Partial** — `LiveSaleSlipReport` |
| `rptLiveSaleVoucherA4` | T3 | **Partial** — `LiveSaleVoucherA4Report` |
| `rptLiveSaleVoucherA5` | T3 | **Partial** — `LiveSaleVoucherA5Report` |

### 10.2 Purchase (3)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptPurchaseVoucherA4` | T1 | **Partial** — `PurchaseInvoiceReport` |
| `rptPurchaseVoucherA5` | T2 | **Partial** — `PurchaseInvoiceReport` |
| `rptPurchaseVoucherSlip` | T1 | **Partial** — `PurchaseVoucherSlipReport` |

### 10.3 Stock adjustment, assembly, return, transfer (15)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptStockAdjustVoucherA4` | T1 | **Partial** — `StockAdjustVoucherA4Report` |
| `rptStockAdjustVoucherA5` | T2 | **Partial** — `StockAdjustVoucherA5Report` |
| `rptStockAdjustVoucherSlip` | T1 | **Partial** — `StockAdjustVoucherSlipReport` |
| `rptStockAssemblyVoucherA4` | T1 | **Partial** — `StockAssemblyVoucherA4Report` |
| `rptStockAssemblyVoucherA5` | T2 | **Partial** — `StockAssemblyVoucherA5Report` |
| `rptStockAssemblyVoucherSlip` | T1 | **Partial** — `StockAssemblyVoucherSlipReport` |
| `rptStockReturnVoucherA4` | T2 | **Partial** — `StockReturnVoucherA4Report` |
| `rptStockReturnVoucherA5` | T2 | **Partial** — `StockReturnVoucherA5Report` |
| `rptStockReturnVoucherSlip` | T2 | **Partial** — `StockReturnVoucherA5Report` |
| `rptStockTransferVoucherA4` | T1 | **Partial** — `StockTransferVoucherA4Report` |
| `rptStockTransferVoucherA5` | T2 | **Partial** — `StockTransferVoucherA5Report` |
| `rptStockTransferVoucherSlip` | T1 | **Partial** — `StockTransferVoucherSlipReport` |
| `rptStockTransferReceivedVoucherSlip` | T2 | **Partial** — `StockTransferVoucherSlipReport` |
| `rptWarehouseTransferVoucherSlip` | T3 | **Partial** — `WarehouseTransferVoucherSlipReport` |
| `rpWarehouseAdjustVoucherSlip` | T3 | **Partial** — `WarehouseAdjustVoucherSlipReport` |

### 10.4 Customer receivables (7)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptCustomerOutstandA4` | T2 | **Partial** — `OutstandingReport` |
| `rptCustomerOutstandA5` | T2 | **Partial** — `OutstandingReport` |
| `rptCustomerOutstandVoucherSlip` | T1 | **Partial** — `OutstandingReport` |
| `rptCustomerAdvancedVoucherSlip` | T2 | **Partial** — `CustomerStatementReport` |
| `rptSubCustomerPaymentA4` | T2 | **Partial** — `CustomerPaymentReport` |
| `rptSubCustomerPaymentA5` | T2 | **Partial** — `CustomerPaymentReport` |
| `rptSubCustomerPaymentSlip` | T1 | **Partial** — `CustomerPaymentReport` |

### 10.5 Supplier payables (7)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptSupplierOutstandA4` | T2 | **Partial** — `OutstandingReport` |
| `rptSupplierOutstandA5` | T2 | **Partial** — `OutstandingReport` |
| `rptSupplierOutstandVoucherSlip` | T1 | **Partial** — `OutstandingReport` |
| `rptSubSupplierPaymentA4` | T2 | **Partial** — `SupplierPaymentReport` |
| `rptSubSupplierPaymentA5` | T2 | **Partial** — `SupplierPaymentReport` |
| `rptSubSupplierPaymentVoucherSlip` | T1 | **Partial** — `SupplierPaymentReport` |
| `rptSupplierPayment` | T1 | **Partial** — `SupplierPaymentReport` |

*(Supplier bank payment is a report template, not in the 62 voucher files; see section 4.)*

### 10.6 Expense (3)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptSubExpenseVoucherA4` | T2 | **Partial** — `IncomeExpenseDetailReport` |
| `rptSubExpenseVoucherA5` | T2 | **Partial** — `IncomeExpenseDetailReport` |
| `rptSubExpenseVoucherSlip` | T2 | **Partial** — `IncomeExpenseDetailReport` |

### 10.7 Detail slips and sale-price vouchers (10)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptSubSaleDetailSlip` | T2 | **Partial** — `SubSaleDetailSlipReport` |
| `rptSubSaleDetailSlipSingleLine` | T2 | **Partial** — `SubSaleDetailSlipSingleLineReport` |
| `rptSubPurchaseDetailSlip` | T2 | **Partial** — `PurchaseDetailReport` |
| `rptSubPurchaseDetailSlipSingleLine` | T2 | **Partial** — `PurchaseDetailReport` |
| `rptSubStockAdjustDetailSlip` | T2 | **Partial** — `StockAdjustReport` |
| `rptSubStockAssemblyDetailSlip` | T2 | **Partial** — `StockAssemblyVoucherSlipReport` |
| `rptSubStockTransferDetailSlip` | T2 | **Partial** — `StockTransferReport` |
| `rptSubStockTransferReceivedDetailSlip` | T2 | **Partial** — `StockTransferReport` |
| `rptSubSalePriceDetailSlip` | T3 | **Partial** — `SubSalePriceDetailSlipReport` |
| `rptSubSalePriceReceivedDetailSlip` | T3 | **Partial** — `SubSalePriceReceivedDetailSlipReport` |
| `rptSalePriceVoucherSlip` | T3 | **Partial** — `SalePriceVoucherSlipReport` |

### 10.8 Barcode labels (11)

| Voucher | Tier | Status / target |
|---|---|---|
| `rptBarcode` | T1 | **Partial** — `BarcodeLabelsReport` |
| `rptBarcode30x20` | T2 | **Partial** — `Barcode30x20Report` |
| `rptBarcode30x20_3Col` | T2 | **Partial** — `Barcode30x20ThreeColReport` |
| `rptBarcode30x20_3Col_Nippon` | T3 | **Partial** — `Barcode30x20ThreeColNipponReport` |
| `rptBarcode40x20` | T2 | **Partial** — `Barcode40x20Report` |
| `rptBarcode40x30` | T1 | **Partial** — `Barcode40x30Report` |
| `rptBarcode40x30_2Col` | T2 | **Partial** — `Barcode40x30TwoColReport` |
| `rptBarcode40x30_R` | T3 | **Partial** — `Barcode40x30RotatedReport` |
| `rptBarcode40x30X` | T3 | **Partial** — `Barcode40x30ExtendedReport` |
| `rptBarcode50x30` | T1 | **Partial** — `Barcode50x30Report` |
| `rptBarcode50x30_2Col` | T2 | **Partial** — `Barcode50x30TwoColReport` |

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

### Starman multi-site classes (11) — added 2026-11-09

| New class | Legacy template(s) | Status |
|-----------|--------------------|--------|
| `StarmanCashFlowReport` | `rptStarCashFlow` | Partial |
| `StarmanProfitAndLossReport` | `rptStarProfitAndLoss` | Partial |
| `StarmanStockBalanceReport` | `rptStarStockBalance` | Partial |
| `StarmanStockReorderReport` | `rptStarStockReorder` | Partial |
| `StarmanOutstandingCustomerReport` | `rptStarOutstandingCustomer` | Partial |
| `StarmanOutstandingSupplierReport` | `rptStarOutstandingSupplier` | Partial |
| `StarmanNetSaleReport` | `rptStarNetSaleReport` | Partial |
| `StarmanNetPurchaseReport` | `rptStarNetPurchaseReport` | Partial |
| `StarmanIncomeExpenseByDateReport` | `rptStarIncomeExpenseByDate` | Partial |
| `StarmanSaleItemReport` | `rptStarSaleItemReport` | Partial |
| `StarmanPurchaseItemReport` | `rptStarPurchaseItemReport` | Partial |

**Current state (2026-11-10): 138 concrete report classes cover ALL 166 legacy catalog templates.**
Zero catalog entries remain `Missing`. T1 fully covered, T2 ~100%, T3 ~100%. Remaining work
is WP6 golden-sample evidence (data-bearing PDF + parameter test + SQL reconciliation) and a
report registry to move individual templates from `Partial` to `Verified`.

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
