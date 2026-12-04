-- Migration 025: Preserve exact source purchase-line attribution on supplier returns
-- Existing return rows remain NULL; application code resolves them only when the product has one active source line.

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS
     WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PurchaseReturnDetails' AND COLUMN_NAME = 'PurchaseDetailId') = 0,
    'ALTER TABLE `PurchaseReturnDetails` ADD COLUMN `PurchaseDetailId` INT NULL AFTER `PurchaseReturnId`',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS
     WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PurchaseReturnDetails' AND INDEX_NAME = 'IX_PurchaseReturnDetails_PurchaseDetailId') = 0,
    'CREATE INDEX `IX_PurchaseReturnDetails_PurchaseDetailId` ON `PurchaseReturnDetails` (`PurchaseDetailId`)',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS
     WHERE CONSTRAINT_SCHEMA = DATABASE() AND TABLE_NAME = 'PurchaseReturnDetails' AND CONSTRAINT_NAME = 'FK_PurchaseReturnDetails_PurchaseDetail') = 0,
    'ALTER TABLE `PurchaseReturnDetails` ADD CONSTRAINT `FK_PurchaseReturnDetails_PurchaseDetail` FOREIGN KEY (`PurchaseDetailId`) REFERENCES `PurchaseDetails` (`Id`) ON DELETE RESTRICT',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
