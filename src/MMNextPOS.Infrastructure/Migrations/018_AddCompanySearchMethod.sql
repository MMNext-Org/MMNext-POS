-- Migration: 018_AddCompanySearchMethod
-- Description: Add SearchMethod column to Companies table for product search matching behavior.
-- Values: 'Contains' (default) or 'StartsWith'. Used by sales forms when filtering products.

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS
     WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Companies' AND COLUMN_NAME = 'SearchMethod') = 0,
    'ALTER TABLE `Companies` ADD COLUMN `SearchMethod` VARCHAR(20) NOT NULL DEFAULT \'Contains\' AFTER `IsActive`',
    'SELECT 1'));

PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
