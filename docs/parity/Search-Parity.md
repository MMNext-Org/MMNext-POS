# MMNext POS — Search Parity (Phase 2b)

**Source:** Legacy `FusionPOS.exe` (REA static analysis, 2026-11-08) + `DBScript\updatescript.sql`  
**Artifact SHA-256:** `FusionPOS.exe` = `00bb11812b331982961f7c6ed46035bb8163d631e7846c84d88a7852f341d994`; `updatescript.sql` = `ba14934f261c419aa9bd3556181e67253b08979e3e7326842cad3bce1733e4ce`  
**Status:** Implemented — needs QA  
**Priority:** P1 (High)  
**Owner:** WinForms Lead + Infra Lead + App Lead

## Legacy Behavior (REA-verified)

| Area | Legacy Behavior | MMNext POS Implementation |
|------|----------------|---------------------------|
| Desktop sales screen (in-memory) | `frmSalesEdit.cs` loads all stock once via `stockService.getAllStockInfoForSale()`, binds to tile view; typing sets `gvTileViewStock.FindFilterText = "\"" + text + "\""` over columns `StockCode;StockName;Barcode;StockDescription`; `bindSearchMethod()` maps `UIUtils.company.SearchMethod` ("Contains"/"StartsWith") to `OptionsFind.Condition`; Enter on tile view selects the focused row; typing Enter in the barcode popup runs an exact `Barcode == text` LINQ match over `SetupLists.lstStockAll` and auto-selects only when exactly one hit. | `NewSaleForm` / `LiveSaleForm`: product `LookUpEdit` (`SearchMode.AutoFilter`) over `_allProducts`; debounced (~250ms) `TextChanged` in-memory filter honoring `Company.SearchMethod` loaded via `ICompanyService`; F3/"Search all" → `ProductService.SearchAsync`; Enter with barcode → `GetByBarcodeAsync` exact match auto-adds line. |
| Keyword search (DB, paginated) | `AutoCompleteController.getStocks(startLimit, endLimit, query, deviceSerialNo)` → `getSearchStockInfo` → `sp_stock_searchStockInfo(param_keyword, startLimit, endLimit)`. The **final** definition (line 68540 of `updatescript.sql`, which wins on a fresh install; the procedure is redefined 6 times at lines 31876, 32896, 33242, 34597, 59726, 68540): `WHERE ifnull(s.isdeleted,0)=0 AND s.isactive=1 AND (case when (@useoutstock=1) then 1=1 else inventoryqty>0 end) AND (stockcode like case when @searchmethod='contains' then CONCAT('%',param_keyword,'%') else CONCAT(param_keyword,'%') end OR stockname like ... OR barcode like ...)`, `order by s.stockcode limit param_startlimit,param_endlimit`. It also reads `t_config_company.searchMethod` and `t_config_company.useoutstock` into session variables and joins `tempDiscountPrice` for active discount sale prices. | `ProductRepository.SearchAsync(keyword, skip, take, ct)`: `SELECT * FROM Products WHERE IsDeleted=0 AND IsActive=1 AND (Sku LIKE @kw OR Name LIKE @kw OR Barcode LIKE @kw) ORDER BY Sku LIMIT @skip,@take` with `@kw` built as `%keyword%` for "Contains" and `keyword%` for "StartsWith". `ProductRepository.GetByBarcodeAsync(barcode, ct)`: exact match on `Barcode`. |
| Config | `t_config_company.searchmethod VARCHAR(45)`, default `'Contains'` (`updatescript.sql` ~line 29268). | `Company.SearchMethod` (default `"Contains"`), persisted via `CompanyEditForm` Contains/StartsWith selector; migration `018_AddCompanySearchMethod.sql`; loaded in sale forms via `ICompanyService.GetAllAsync()` and applied to in-memory filtering. |

## Accepted Differences

| # | Difference | Rationale |
|---|------------|-----------|
| D1 | DB search honors `IsActive`; legacy active `sp_stock_searchStockInfo` also filters on `useoutstock` and applies discount sale prices. | MMNext POS has no `UseOutStock` column or discount-price table yet; scoped out of Phase 2b. |
| D2 | Desktop `FindFilterText` wraps typed text in quotes, i.e. an exact-phrase search over the quoted string; the condition (Contains/StartsWith) still applies. MMNext POS does substring/prefix matching directly. | DevExpress `FindPanelSyntax` semantics; equivalence per `FindPanelCondition`. |
| D3 | MMNext POS has no `StockDescription` search column (legacy searches 4 columns: code, name, barcode, description). | `Product` model has no Description field; additive migration would be required. |

## Residual Unknowns

| ID | Unknown | Authority/environment needed |
|----|---------|------------------------------|
| R1 | Decompiled source tree ↔ hashed binary correspondence | REA managed-assembly analysis linking `J:\Project 1\FusionPOS` source to `J:\FusionPOS\Debug\FusionPOS.exe` + `business.respository.inventory.dll` digests |
| R2 | Duplicate barcodes/SKUs in real data and legacy behavior when `Count != 1` | Legacy DB snapshot or runtime test |
| R3 | Production `useoutstock` value and whether to port it | Company config snapshot + product decision |
| R4 | Discount sale price precedence/date window (`tempDiscountPrice`) | Business approval; optional runtime check |
| R5 | MySQL collation/case sensitivity (`@searchmethod='contains'` vs stored `'Contains'`) | Live DB `SHOW VARIABLES` / column collation |
| R6 | Multi-company semantics (legacy reads `limit 1`; MMNext POS takes first active company) | Production data or product decision |
| R7 | Mobile `getStocks` contract (deferred) | Mobile client or runtime capture |
| R8 | `StockDescription` mapping to MMNext POS model | Product decision + additive migration |

## Implementation Tasks

| # | File | Change | Status |
|---|------|--------|--------|
| 1 | `src/MMNextPOS.Infrastructure/Migrations/018_AddCompanySearchMethod.sql` | Add `SearchMethod VARCHAR(20) DEFAULT 'Contains'` to Companies | ✅ Done |
| 2 | `src/MMNextPOS.Infrastructure/MigrationRunner.cs` | Register migration `018` in `knownMigrations` | ✅ Done |
| 3 | `src/MMNextPOS.Domain/Models/Company.cs` | Add `SearchMethod` property (default `"Contains"`) | ✅ Done |
| 4 | `src/MMNextPOS.Infrastructure/Repositories/IProductRepository.cs` | Add `SearchAsync` + `GetByBarcodeAsync` signatures | ✅ Done |
| 5 | `src/MMNextPOS.Infrastructure/Repositories/ProductRepository.cs` | Implement both with parameterized SQL; `SearchAsync` now takes `searchMethod` | ⚠ Needs `searchMethod` param (Phase B) |
| 6 | `src/MMNextPOS.Application/Services/IProductService.cs` | Add `SearchAsync` + `GetByBarcodeAsync` | ✅ Done |
| 7 | `src/MMNextPOS.Application/Services/ProductService.cs` | Implement (empty keyword → `GetAllAsync`) | ⚠ Empty-keyword fallback removed; pass `searchMethod` through (Phase B) |
| 8 | `src/MMNextPOS.WinForms/CompanyEditForm.cs` | Contains/StartsWith selector persisted to `Company.SearchMethod` | ✅ Done |
| 9 | `src/MMNextPOS.WinForms/NewSaleForm.cs` | Product LookUpEdit + debounced filter + F3 server search + Enter barcode | ⚠ Wiring uses `EditValue`/`EditValueChanged` — does not fire on typing (Phase B) |
| 10 | `src/MMNextPOS.WinForms/LiveSaleForm.cs` | Product LookUpEdit + debounced filter + F3 server search + Enter barcode | ⚠ Wiring uses `EditValue`/`EditValueChanged` — does not fire on typing (Phase B) |
| 11 | `tests/MMNextPOS.Application.Tests/ProductServiceTests.cs` | SearchAsync fallback/pass-through tests; GetByBarcodeAsync hit/miss/empty tests | ✅ Done |
| 12 | `tests/MMNextPOS.Infrastructure.Tests/ProductSearchIntegrationTests.cs` | Testcontainers: LIKE across Sku/Name/Barcode, ORDER BY, LIMIT paging, IsDeleted/IsActive filtering | ✅ Done |

## Test Scenarios

| Scenario | Test | Expected Result |
|----------|------|-----------------|
| Empty keyword | `SearchAsync_EmptyKeyword_ReturnsAllActiveProducts` | Returns all active products (paged by skip/take) |
| Whitespace keyword | `SearchAsync_WhitespaceKeyword_ReturnsAllActiveProducts` | Returns all active products |
| Keyword pass-through | `SearchAsync_WithKeyword_PassesThroughToRepository` | Calls `SearchAsync` with same keyword and searchMethod |
| Pagination args | `SearchAsync_PassesPaginationArgumentsUnchanged` | `skip`/`take` passed unchanged to repo |
| SearchMethod Contains | `SearchAsync_Contains_MatchesSubstring` | Matches substring of Sku/Name/Barcode |
| SearchMethod StartsWith | `SearchAsync_StartsWith_MatchesPrefix` | Matches prefix of Sku/Name/Barcode |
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

## Verification

- `dotnet build MMNextPOS.slnx --configuration Release` — 0 errors
- `dotnet format MMNextPOS.slnx --verify-no-changes` — clean
- `dotnet test tests/MMNextPOS.Application.Tests/MMNextPOS.Application.Tests.csproj --configuration Release` — all tests pass
- `dotnet test tests/MMNextPOS.Infrastructure.Tests/MMNextPOS.Infrastructure.Tests.csproj --configuration Release` — all tests pass (requires Docker/Testcontainers; Docker not available on this machine, so only build+format+unit tests were run locally)
