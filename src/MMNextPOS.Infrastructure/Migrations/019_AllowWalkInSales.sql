-- Migration: 019_AllowWalkInSales.sql
-- Allow fully paid walk-in sales to omit a customer while retaining the existing foreign keys.
-- Unpaid sales without a customer are rejected by SalesService before the sale is persisted.

SET @sql := (SELECT IF(
    (SELECT IS_NULLABLE FROM INFORMATION_SCHEMA.COLUMNS
     WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'CustomerId') = 'NO',
    'ALTER TABLE Sales MODIFY COLUMN CustomerId INT NULL',
    'SELECT 1'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT IS_NULLABLE FROM INFORMATION_SCHEMA.COLUMNS
     WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Invoices' AND COLUMN_NAME = 'CustomerId') = 'NO',
    'ALTER TABLE Invoices MODIFY COLUMN CustomerId INT NULL',
    'SELECT 1'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
