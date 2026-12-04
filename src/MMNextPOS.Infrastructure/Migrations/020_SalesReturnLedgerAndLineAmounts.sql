-- Migration: 020_SalesReturnLedgerAndLineAmounts
-- Description: Preserve exact sale/return line amounts, allow walk-in returns, and make return requests idempotent.
-- This migration is intentionally not applied as part of this task.

-- Existing sale detail tables predate the richer SaleDetail model. Persist the
-- values used by the original sale so later returns cannot trust edited prices.
SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SaleDetails' AND COLUMN_NAME = 'DiscountAmount') = 0,
    'ALTER TABLE `SaleDetails` ADD COLUMN `DiscountAmount` DECIMAL(18,2) NOT NULL DEFAULT 0 AFTER `UnitPrice`',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SaleDetails' AND COLUMN_NAME = 'TaxAmount') = 0,
    'ALTER TABLE `SaleDetails` ADD COLUMN `TaxAmount` DECIMAL(18,2) NOT NULL DEFAULT 0 AFTER `DiscountAmount`',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SaleDetails' AND COLUMN_NAME = 'LineTotal') = 0,
    'ALTER TABLE `SaleDetails` ADD COLUMN `LineTotal` DECIMAL(18,2) NOT NULL DEFAULT 0 AFTER `TaxAmount`',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SaleDetails' AND COLUMN_NAME = 'DiscountPercentage') = 0,
    'ALTER TABLE `SaleDetails` ADD COLUMN `DiscountPercentage` DECIMAL(9,4) NOT NULL DEFAULT 0 AFTER `LineTotal`',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

-- Historical line pricing fields were not persisted by the old sale writer;
-- preserve the best source value available for those rows.
UPDATE `SaleDetails`
SET `LineTotal` = ROUND(`Quantity` * `UnitPrice` - `DiscountAmount` + `TaxAmount`, 2)
WHERE `LineTotal` = 0 AND `Quantity` > 0;

-- A walk-in sale has no customer foreign key; the return record must still be
-- retained and tied to its original sale.
SET @sql := (SELECT IF(
    (SELECT IS_NULLABLE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SalesReturns' AND COLUMN_NAME = 'CustomerId') = 'NO',
    'ALTER TABLE `SalesReturns` MODIFY COLUMN `CustomerId` INT NULL',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SalesReturns' AND COLUMN_NAME = 'RequestKey') = 0,
    'ALTER TABLE `SalesReturns` ADD COLUMN `RequestKey` CHAR(32) NULL AFTER `ReturnNo`',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SalesReturns' AND COLUMN_NAME = 'RequestHash') = 0,
    'ALTER TABLE `SalesReturns` ADD COLUMN `RequestHash` CHAR(64) NULL AFTER `RequestKey`',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SalesReturns' AND INDEX_NAME = 'UX_SalesReturns_RequestKey') = 0,
    'CREATE UNIQUE INDEX `UX_SalesReturns_RequestKey` ON `SalesReturns` (`RequestKey`)',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SalesReturnDetails' AND COLUMN_NAME = 'LineTotal') = 0,
    'ALTER TABLE `SalesReturnDetails` ADD COLUMN `LineTotal` DECIMAL(18,2) NOT NULL DEFAULT 0 AFTER `UnitPrice`',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

UPDATE `SalesReturnDetails`
SET `LineTotal` = ROUND(`Quantity` * `UnitPrice`, 2)
WHERE `LineTotal` = 0 AND `Quantity` > 0;
