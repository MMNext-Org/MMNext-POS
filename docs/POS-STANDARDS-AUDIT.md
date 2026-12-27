# POS Standards Audit — MMNext POS

Audit date: 2026-12-23. Branch: `feat/tenant-isolation`.
Legend: ✅ meets standard · ⚠️ partial/weak · ❌ missing before this change ·
🆕 added in this change (service + persistence; WinForms wiring noted where pending).

## Sales
| Item | Status | Evidence / note |
|---|---|---|
| Barcode scan | ✅ | NewSale/LiveSale scan+Enter, wedge scanner settings, `BarcodeService` |
| Qty/price edit | ✅ | NewSale grid edits with stock/price clamps |
| Discount line + bill | ✅ | `SaleDetail.DiscountAmount/Percentage`, header `Sale.DiscountAmount` |
| Tax | ✅ | Line/header tax, `TaxService`/`TaxRateService`, Commercial Tax seed |
| Split payment | ✅ | `SplitPaymentService` + `SplitTenderDialog` in NewSale checkout; one Payments row per applied tender, change only from cash, non-cash overpay rejected, credit shortfall = outstanding (credit limit enforced) |
| Hold/resume draft | ✅ | `SaleTemp`/`SalesHoldForm`, draft resume |
| Void/refund with permission | ✅ | `PosUiGuard` + `ManagerApprovalDialog` enforced in SalesListPage void and SalesReturns create/edit; discount >10% and price override gated in NewSale; approvals audit-logged |
| Receipt reprint | ⚠️ | `SaleReceipt.IsReprint` + print router exist; no explicit reprint-permission/audit UI yet |
| Customer display | 🆕 | `CustomerDisplayService` fixed-width pole-display lines. Hardware/second-screen wiring pending |

## Cash management
| Item | Status | Evidence / note |
|---|---|---|
| Shift open/close | 🆕 | `CashShift` table (migration 030) + repository with open-shift lookup |
| Cash in/out | 🆕 | `CashMovement`; reason required when cash leaves drawer |
| Z-report | 🆕 | `CashShiftService.BuildReport("Z")`: counted cash required, variance, closes shift, second Z blocked |
| X-report | 🆕 | Mid-shift read, does not close |
| Drawer reconciliation | 🆕 | Expected = float + cash sales − refunds + in − out; Over/Short/Balanced with tolerance |
| Denomination count | 🆕 | Myanmar denominations 20,000–50, `DenominationTotal` |
| Cash drawer kick | ✅ | ESC/POS drawer pulse, cash sales only |
| Shift UI (open/close screens) | ✅ | `CashShiftPage` in sidebar (Admin/Manager/Cashier): open float, cash in/out with reason + manager gate for money-out, denomination count, X/Z report; cash sales/refunds auto-post to the open shift at checkout/void |

## Inventory
| Item | Status | Evidence / note |
|---|---|---|
| Stock count/stocktake | ✅ | `StocktakePage` in sidebar (Admin/Manager/Warehouse): blind count, barcode scan +1, save/resume, variance/shrinkage at cost, manager approval over threshold, stock + per-location adjustment on complete |
| Low stock alert | ✅ | `MinStockAlertLevel`, dashboard, assistant low-stock tool |
| Expiry/batch | ✅ | `ExpiryManagementService`, `SerialBatch`, batch-tracked flag |
| Serial number | ✅ | `SerialNumberService`, serial tables (migration 015) |
| Unit conversion | 🆕 | `UnitConversionService`: dozen/box/case/pack/kg/g/L/ml + shop pack-factor overrides, price-per-unit |
| Reorder | ✅ | `ReorderPoint`, demand forecast + reorder suggestion, reorder report |
| Per-location stock | ✅ | Migration 029 `ProductLocationStocks`, enforced outbound |

## Customer
| Item | Status | Evidence / note |
|---|---|---|
| Loyalty points | ✅ | Earn on amount paid + redeem (min 100, 20% bill cap) wired in NewSale checkout; ledger + customer balance updated in the sale transaction; points shown on the sale |
| Credit/debt | ✅ | Outstanding/ageing + `Customers.CreditLimit` enforced at checkout (existing open outstanding counts against the limit) |
| Customer history | ✅ | Customer edit History tab with sales history |

## User / security
| Item | Status | Evidence / note |
|---|---|---|
| Role permissions granular | 🆕 | `PosPermissions` + role matrix (Admin/Manager/Cashier/Warehouse); menu roles alone were not authorization |
| Audit log | ✅ | `AuditService` written per write action |
| PIN login cashier | ✅ | `Users.PinHash` (BCrypt), 4–6 digit PIN, lockout after 5 failures/5 min; `PinPadDialog` on LoginForm, admin sets PIN from Users page (Set PIN) |
| Manager approval override | ✅ | Thresholds enforced in UI via `PosUiGuard`: void/refund/price-override/cash-out/stocktake-approve/shift-close; discount >10%; approver verified by password or PIN and must hold the permission |
| Tenant isolation | ✅ | TenantId everywhere, composite uniques, cross-tenant blocked |

## Reports
| Item | Status | Evidence / note |
|---|---|---|
| Daily sales | ✅ | `DailySaleSummaryReport` + 134 report classes |
| X/Z | 🆕 | See cash management |
| Profit margin | ✅ | Profit reports + product CostPrice margin cap in sale plans |
| Tax report | ✅ | `SalesTaxReport` |
| Payment method breakdown | ✅ | `PaymentBreakdownPage` (Admin/Manager): tender mix + share % by date range from per-tender Payments rows, per-terminal takings, CSV export |

## System
| Item | Status | Evidence / note |
|---|---|---|
| Backup/restore | ✅ | `BackupService`, database dump, restore helper |
| Offline mode | ✅ | Offline-first desktop, sync outbox + worker idles without endpoint |
| Multi-terminal | ✅ | Sale rows stamp `TerminalId` (machine name + fingerprint prefix) and `CashShiftId` (migration 031); per-terminal takings in Payment Report |
| Data export | ✅ | CSV export (UTF-8 BOM) from reports/grids, PDF via print engine |
| Auto-update | ✅ | GitHub Releases check + SHA-256 verify, prompt only |

## Remaining gaps (priority order)
1. Receipt reprint permission + audit entry; customer-display hardware output.
2. LiveSale checkout does not yet offer split tender / loyalty (NewSale does).
3. Migrations 030+031 not yet run against Leo's real MySQL; WinForms screens
   need a Windows run-through (build-verified only in the sandbox).

## Verification
- Application build: 0 errors.
- New logic verified by console harness (16 checks PASS) because the sandbox
  testhost cannot connect; xUnit suite `PosStandardsTests` added for CI/Windows.
- Migration 030 is idempotent (CREATE IF NOT EXISTS + guarded column adds) and
  registered in `MigrationRunner`; not yet run against Leo's real MySQL.

## UI wiring batch (2026-12-24)
- WinForms: `SplitTenderDialog`, `CashShiftPage`, `StocktakePage`,
  `PinPadDialog`, `ManagerApprovalDialog` + `PosUiGuard`,
  `PaymentBreakdownPage`; NewSale checkout (discount %, loyalty redeem,
  split tender, terminal/shift stamping), LoginForm PIN login, sidebar
  entries by role, void/refund gates, Users-page Set PIN.
- Application: `PosAuthService` (PIN login + manager approval),
  `PaymentBreakdownService` + `TerminalIdFactory`; `SalesService` split
  tender persistence, loyalty earn/redeem ledger, credit-limit check,
  cash-shift drawer totals. Migration 031 (Sale TerminalId/CashShiftId/
  loyalty points), idempotent guarded column adds.
- Verification: full solution build 0 errors; `PosStandardsUiTests`
  (10 tests) + existing `PosStandardsTests`/`SalesServiceTests` run via
  console harness (sandbox testhost cannot connect) — all PASS.
