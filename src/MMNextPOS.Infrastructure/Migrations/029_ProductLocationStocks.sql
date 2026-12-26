-- Migration: 029_ProductLocationStocks
-- Description: Per-location stock balances. Products.StockQuantity stays the
-- global total; ProductLocationStocks tracks how much of a product sits at
-- each warehouse/branch. Rows are created by inbound moves (purchase,
-- transfer-in, stock receive) so no backfill is required for existing data.
-- Tenant-isolated like every business table (composite unique per tenant).
--
-- Idempotent: CREATE TABLE IF NOT EXISTS.

CREATE TABLE IF NOT EXISTS ProductLocationStocks (
    Id INT NOT NULL AUTO_INCREMENT,
    TenantId INT NOT NULL DEFAULT 1,
    ProductId INT NOT NULL,
    LocationId INT NOT NULL,
    Quantity INT NOT NULL DEFAULT 0,
    CreatedBy INT NULL,
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedBy INT NULL,
    UpdatedAt DATETIME NULL,
    IsDeleted TINYINT(1) NOT NULL DEFAULT 0,
    PRIMARY KEY (Id),
    UNIQUE KEY UQ_ProductLocationStocks_TenantProductLocation (TenantId, ProductId, LocationId),
    KEY IX_ProductLocationStocks_Location (TenantId, LocationId),
    KEY IX_ProductLocationStocks_Product (TenantId, ProductId)
) ENGINE=InnoDB;
