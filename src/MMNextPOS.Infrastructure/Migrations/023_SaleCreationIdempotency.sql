-- Migration: 023_SaleCreationIdempotency
-- Description: Make sale creation safely retryable with a unique request key and original receipt snapshot.

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'RequestKey') = 0,
    'ALTER TABLE `Sales` ADD COLUMN `RequestKey` CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NULL AFTER `InvoiceNo`',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'RequestHash') = 0,
    'ALTER TABLE `Sales` ADD COLUMN `RequestHash` CHAR(64) CHARACTER SET ascii COLLATE ascii_bin NULL AFTER `RequestKey`',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'ReceiptText') = 0,
    'ALTER TABLE `Sales` ADD COLUMN `ReceiptText` MEDIUMTEXT NULL AFTER `RequestHash`',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND INDEX_NAME = 'UX_Sales_RequestKey') = 0,
    'CREATE UNIQUE INDEX `UX_Sales_RequestKey` ON `Sales` (`RequestKey`)',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
