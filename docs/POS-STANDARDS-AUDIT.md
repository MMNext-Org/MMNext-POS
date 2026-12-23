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
| Split payment | 🆕 | `SplitPaymentService`: multi-tender, change only from cash, non-cash overpay rejected, credit shortfall gated. UI tender dialog still pending |
| Hold/resume draft | ✅ | `SaleTemp`/`SalesHoldForm`, draft resume |
| Void/refund with permission | ⚠️→🆕 | Return logic existed (prorated, duplicate-line safe); permission gate now defined in `PosSecurityService` (cashier cannot void, refunds need manager). Enforce in forms next |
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
| Shift UI (open/close screens) | ❌ | Next UI batch; service/persistence ready |

## Inventory
| Item | Status | Evidence / note |
|---|---|---|
| Stock count/stocktake | 🆕 | `Stocktake`/`StocktakeLine` + variance/shrinkage valuation, manager approval over threshold, adjustment list. Counting UI pending |
| Low stock alert | ✅ | `MinStockAlertLevel`, dashboard, assistant low-stock tool |
| Expiry/batch | ✅ | `ExpiryManagementService`, `SerialBatch`, batch-tracked flag |
| Serial number | ✅ | `SerialNumberService`, serial tables (migration 015) |
| Unit conversion | 🆕 | `UnitConversionService`: dozen/box/case/pack/kg/g/L/ml + shop pack-factor overrides, price-per-unit |
| Reorder | ✅ | `ReorderPoint`, demand forecast + reorder suggestion, reorder report |
| Per-location stock | ✅ | Migration 029 `ProductLocationStocks`, enforced outbound |

## Customer
| Item | Status | Evidence / note |
|---|---|---|
| Loyalty points | 🆕 | `LoyaltyService` earn/redeem (bill-% cap, minimum, expiry) + `LoyaltyTransactions` ledger + `Customers.LoyaltyPoints`. Checkout wiring pending |
| Credit/debt | ✅→🆕 | Outstanding/ageing existed; `Customers.CreditLimit` added (enforce at checkout next) |
| Customer history | ✅ | Customer edit History tab with sales history |

## User / security
| Item | Status | Evidence / note |
|---|---|---|
| Role permissions granular | 🆕 | `PosPermissions` + role matrix (Admin/Manager/Cashier/Warehouse); menu roles alone were not authorization |
| Audit log | ✅ | `AuditService` written per write action |
| PIN login cashier | 🆕 | `Users.PinHash` (BCrypt), 4–6 digit PIN, lockout after 5 failures/5 min. Login UI wiring pending |
| Manager approval override | 🆕 | Thresholds: void/refund/price-override/no-sale drawer/stock-adjust always; discount >10% |
| Tenant isolation | ✅ | TenantId everywhere, composite uniques, cross-tenant blocked |

## Reports
| Item | Status | Evidence / note |
|---|---|---|
| Daily sales | ✅ | `DailySaleSummaryReport` + 134 report classes |
| X/Z | 🆕 | See cash management |
| Profit margin | ✅ | Profit reports + product CostPrice margin cap in sale plans |
| Tax report | ✅ | `SalesTaxReport` |
| Payment method breakdown | ⚠️ | Payment method stored per sale; dedicated breakdown report should be added using split-tender breakdown |

## System
| Item | Status | Evidence / note |
|---|---|---|
| Backup/restore | ✅ | `BackupService`, database dump, restore helper |
| Offline mode | ✅ | Offline-first desktop, sync outbox + worker idles without endpoint |
| Multi-terminal | ⚠️ | Device binding (motherboard/HDD hash), tenant/location; sale rows have no terminal id yet |
| Data export | ✅ | CSV export (UTF-8 BOM) from reports/grids, PDF via print engine |
| Auto-update | ✅ | GitHub Releases check + SHA-256 verify, prompt only |

## Remaining gaps (priority order)
1. WinForms wiring: split-tender dialog, shift open/close + denomination screen,
   stocktake counting screen, PIN pad login, manager-approval prompt, loyalty at checkout.
2. Enforce `PosPermissions` + credit limit in sale/void/refund flows (service rules ready).
3. Payment-method breakdown report; terminal id on sales for multi-terminal Z-reports.
4. Receipt reprint permission + audit entry; customer-display hardware output.

## Verification
- Application build: 0 errors.
- New logic verified by console harness (16 checks PASS) because the sandbox
  testhost cannot connect; xUnit suite `PosStandardsTests` added for CI/Windows.
- Migration 030 is idempotent (CREATE IF NOT EXISTS + guarded column adds) and
  registered in `MigrationRunner`; not yet run against Leo's real MySQL.
