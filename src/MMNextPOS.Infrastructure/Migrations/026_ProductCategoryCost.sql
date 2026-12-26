-- Migration 026: Product category + cost columns
-- CategoryId (Categories.Id, nullable = uncategorised) drives sale-plan
-- same-category bundle pairing; CostPrice (nullable = unknown) drives the
-- sale-plan margin cap so promos never sell below cost + minimum margin.
-- No FK constraint: category rows are tenant-scoped and soft-deleted, so a
-- hard FK would block category cleanup; the app validates on save.
-- Idempotent: table/column/index existence guarded via INFORMATION_SCHEMA.

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Products') = 0 OR (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Products' AND COLUMN_NAME = 'CategoryId') > 0, 'SELECT 1', 'ALTER TABLE `Products` ADD COLUMN `CategoryId` INT NULL'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Products') = 0 OR (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Products' AND COLUMN_NAME = 'CostPrice') > 0, 'SELECT 1', 'ALTER TABLE `Products` ADD COLUMN `CostPrice` DECIMAL(18,2) NULL'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Products') = 0 OR (SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Products' AND INDEX_NAME = 'IX_Products_Tenant_Category') > 0, 'SELECT 1', 'ALTER TABLE `Products` ADD INDEX `IX_Products_Tenant_Category` (`TenantId`, `CategoryId`)'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
