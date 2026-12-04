-- Migration 019: Persist sale money breakdown
-- Applied by: DatabaseInitializer / MigrationRunner
-- Description:
--   The service layer computed line discounts, taxes, and line totals in memory but the
--   schema only stored Quantity/UnitPrice. Header-level discount/tax/paid/change/payment
--   method were not stored at all, so receipts, reports, and AR reconciliation could not
--   reconstruct a transaction. This migration adds the missing money columns.
--
-- Idempotent: every column is guarded with an INFORMATION_SCHEMA check so the script can be
-- re-run safely. PREPARE statements must not contain trailing semicolons (MySQL 8).

-- ============================================================
-- Sales header money columns
-- ============================================================

-- Sales.SubTotal
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'SubTotal') > 0, 'SELECT 1', 'ALTER TABLE Sales ADD COLUMN SubTotal DECIMAL(18,2) NOT NULL DEFAULT 0'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- Sales.DiscountAmount
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'DiscountAmount') > 0, 'SELECT 1', 'ALTER TABLE Sales ADD COLUMN DiscountAmount DECIMAL(18,2) NOT NULL DEFAULT 0'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- Sales.TaxAmount
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'TaxAmount') > 0, 'SELECT 1', 'ALTER TABLE Sales ADD COLUMN TaxAmount DECIMAL(18,2) NOT NULL DEFAULT 0'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- Sales.NetAmount
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'NetAmount') > 0, 'SELECT 1', 'ALTER TABLE Sales ADD COLUMN NetAmount DECIMAL(18,2) NOT NULL DEFAULT 0'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- Sales.PaidAmount
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'PaidAmount') > 0, 'SELECT 1', 'ALTER TABLE Sales ADD COLUMN PaidAmount DECIMAL(18,2) NOT NULL DEFAULT 0'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- Sales.ChangeAmount
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'ChangeAmount') > 0, 'SELECT 1', 'ALTER TABLE Sales ADD COLUMN ChangeAmount DECIMAL(18,2) NOT NULL DEFAULT 0'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- Sales.PaymentMethod
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'PaymentMethod') > 0, 'SELECT 1', 'ALTER TABLE Sales ADD COLUMN PaymentMethod VARCHAR(50) NULL'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- ============================================================
-- SaleDetails money columns
-- ============================================================

-- SaleDetails.DiscountAmount
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SaleDetails' AND COLUMN_NAME = 'DiscountAmount') > 0, 'SELECT 1', 'ALTER TABLE SaleDetails ADD COLUMN DiscountAmount DECIMAL(18,2) NOT NULL DEFAULT 0'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- SaleDetails.TaxAmount
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SaleDetails' AND COLUMN_NAME = 'TaxAmount') > 0, 'SELECT 1', 'ALTER TABLE SaleDetails ADD COLUMN TaxAmount DECIMAL(18,2) NOT NULL DEFAULT 0'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- SaleDetails.LineTotal
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SaleDetails' AND COLUMN_NAME = 'LineTotal') > 0, 'SELECT 1', 'ALTER TABLE SaleDetails ADD COLUMN LineTotal DECIMAL(18,2) NOT NULL DEFAULT 0'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- SaleDetails.DiscountPercentage
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SaleDetails' AND COLUMN_NAME = 'DiscountPercentage') > 0, 'SELECT 1', 'ALTER TABLE SaleDetails ADD COLUMN DiscountPercentage DECIMAL(18,2) NOT NULL DEFAULT 0'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- ============================================================
-- Backfill: legacy rows only had TotalAmount. Preserve their meaning by treating the
-- stored total as the net amount unless a later migration backfills a breakdown.
--
-- PaidAmount is deliberately NOT inferred from the existence of a Payment row: sales
-- created before this migration also received a phantom open outstanding (audit finding
-- F-01), so guessing "paid" would hide the inconsistency. Historical reconciliation is a
-- separate, auditable data-repair task (WP13 / AO-18).
-- ============================================================
UPDATE Sales
SET NetAmount = TotalAmount
WHERE NetAmount = 0 AND TotalAmount <> 0;

UPDATE Sales
SET SubTotal = TotalAmount
WHERE SubTotal = 0 AND NetAmount <> 0;

-- SaleDetails.LineTotal backfill for rows written before this migration.
UPDATE SaleDetails
SET LineTotal = Quantity * UnitPrice
WHERE LineTotal = 0 AND Quantity * UnitPrice <> 0;
