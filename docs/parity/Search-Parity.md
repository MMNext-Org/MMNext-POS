# MMNext POS — Search Parity (Phase 2b)

**Source:** Legacy `FusionPOS.exe` + `business.respository.inventory.dll` (REA static analysis, 2026-11-08)  
**Status:** Implemented — needs QA  
**Priority:** P1 (High)  
**Owner:** WinForms Lead + Infra Lead + App Lead

## Legacy Behavior (REA-verified)

| Area | Legacy Behavior | MMNext POS Implementation |
|------|----------------|---------------------------|
| Desktop sales screen (in-memory) | `frmSalesEdit.cs` loads all stock once, binds to tile view; typing sets `FindFilterText`; `bindSearchMethod()` maps `UIUtils.company.SearchMethod` ("Contains"/"StartsWith") to grid find condition; Enter runs exact-barcode LINQ match and auto-selects single hit. | `NewSaleForm` / `LiveSaleForm`: product `LookUpEdit` (`SearchMode.AutoFilter`) over `_allProducts`; debounced (~250ms) `TextChanged` in-memory filter honoring `Company.SearchMethod` loaded via `ICompanyService`; F3/"Search all" → `ProductService.SearchAsync`; Enter with barcode → `GetByBarcodeAsync` exact match auto-adds line. |
| Keyword search (DB, paginated) | `AutoCompleteController.getStocks(startLimit, endLimit, query, deviceSerialNo)` → `getSearchStockInfo` → `sp_stock_searchStockInfo(param_keyword, startLimit, endLimit)`: `WHERE isdeleted=0 AND (stockcode LIKE CONCAT('%',kw,'%') OR stockname LIKE ... OR barcode LIKE ...)` `ORDER BY stockcode LIMIT startLimit,endLimit`. | `ProductRepository.SearchAsync(keyword, skip, take, ct)`: `SELECT * FROM Products WHERE IsDeleted=0 AND IsActive=1 AND (Sku LIKE @kw OR Name LIKE @kw OR Barcode LIKE @kw) ORDER BY Sku LIMIT @skip,@take`. `ProductRepository.GetByBarcodeAsync(barcode, ct)`: exact match on `Barcode`. |
| Config | `t_config_company.searchmethod VARCHAR(45)`, default `'Contains'`. | `Company.SearchMethod` (default `"Contains"`), persisted via `CompanyEditForm` Contains/StartsWith selector; migration `018_AddCompanySearchMethod.sql`; loaded in sale forms via `ICompanyService.GetAllAsync()` and applied to in-memory filtering. |

## Implementation Tasks

| # | File | Change | Status |
|---|------|--------|--------|
| 1 | `src/MMNextPOS.Infrastructure/Migrations/018_AddCompanySearchMethod.sql` | Add `SearchMethod VARCHAR(20) DEFAULT 'Contains'` to Companies | ✅ Done |
| 2 | `src/MMNextPOS.Infrastructure/MigrationRunner.cs` | Register migration `018` in `knownMigrations` | ✅ Done |
| 3 | `src/MMNextPOS.Domain/Models/Company.cs` | Add `SearchMethod` property (default `"Contains"`) | ✅ Done |
| 4 | `src/MMNextPOS.Infrastructure/Repositories/IProductRepository.cs` | Add `SearchAsync` + `GetByBarcodeAsync` signatures | ✅ Done |
| 5 | `src/MMNextPOS.Infrastructure/Repositories/ProductRepository.cs` | Implement both with parameterized SQL | ✅ Done |
| 6 | `src/MMNextPOS.Application/Services/IProductService.cs` | Add `SearchAsync` + `GetByBarcodeAsync` | ✅ Done |
| 7 | `src/MMNextPOS.Application/Services/ProductService.cs` | Implement (empty keyword → `GetAllAsync`) | ✅ Done |
| 8 | `src/MMNextPOS.WinForms/CompanyEditForm.cs` | Contains/StartsWith selector persisted to `Company.SearchMethod` | ✅ Done |
| 9 | `src/MMNextPOS.WinForms/NewSaleForm.cs` | Product LookUpEdit + debounced filter + F3 server search + Enter barcode + `ICompanyService.SearchMethod` wiring | ✅ Done |
| 10 | `src/MMNextPOS.WinForms/LiveSaleForm.cs` | Product LookUpEdit + debounced filter + F3 server search + Enter barcode + `ICompanyService.SearchMethod` wiring | ✅ Done |
| 11 | `tests/MMNextPOS.Application.Tests/ProductServiceTests.cs` | SearchAsync fallback/pass-through tests; GetByBarcodeAsync hit/miss/empty tests | ✅ Done |
| 12 | `tests/MMNextPOS.Infrastructure.Tests/ProductSearchIntegrationTests.cs` | Testcontainers: LIKE across Sku/Name/Barcode, ORDER BY, LIMIT paging, IsDeleted/IsActive filtering | ✅ Done |

## Test Scenarios

| Scenario | Test | Expected Result |
|----------|------|-----------------|
| Empty keyword | `SearchAsync_EmptyKeyword_FallsBackToAllProducts` | Returns all active products via `GetAllAsync` |
| Whitespace keyword | `SearchAsync_WhitespaceKeyword_FallsBackToAllProducts` | Returns all active products |
| Keyword pass-through | `SearchAsync_WithKeyword_PassesThroughToRepository` | Calls `SearchAsync` with same keyword |
| Pagination args | `SearchAsync_PassesPaginationArgumentsUnchanged` | `skip`/`take` passed unchanged to repo |
| Barcode hit | `GetByBarcodeAsync_BarcodeHit_ReturnsProduct` | Returns matching product |
| Barcode miss | `GetByBarcodeAsync_BarcodeMiss_ReturnsNull` | Returns null |
| Empty barcode | `GetByBarcodeAsync_EmptyBarcode_ReturnsNull` | Returns null, no repo call |
| Whitespace barcode | `GetByBarcodeAsync_WhitespaceBarcode_ReturnsNull` | Returns null, no repo call |
| LIKE across fields | `SearchAsync_MatchesAcrossSkuNameAndBarcode` | Matches SKU, Name, or Barcode |
| ORDER BY Sku | `SearchAsync_OrderedBySku` | Results ordered by Sku |
| LIMIT paging | `SearchAsync_PaginationLimitsResults` | `take` limits results; pages don't overlap |
| IsDeleted/IsActive filter | `SearchAsync_FiltersOutInactiveAndDeleted` | Excludes inactive/deleted products |
| Exact barcode | `GetByBarcodeAsync_ExactMatch_ReturnsProduct` | Returns product for exact barcode |
| No barcode match | `GetByBarcodeAsync_NoMatch_ReturnsNull` | Returns null |
| Empty barcode repo | `GetByBarcodeAsync_EmptyBarcode_ReturnsNull` | Returns null |

## Accepted Differences

None — implementation mirrors legacy behavior.

## Verification

- `dotnet build MMNextPOS.slnx --configuration Release` — 0 errors
- `dotnet format MMNextPOS.slnx --verify-no-changes` — clean
- `dotnet test tests/MMNextPOS.Application.Tests/MMNextPOS.Application.Tests.csproj --configuration Release` — all tests pass
- `dotnet test tests/MMNextPOS.Infrastructure.Tests/MMNextPOS.Infrastructure.Tests.csproj --configuration Release` — all tests pass (requires Docker/Testcontainers)
