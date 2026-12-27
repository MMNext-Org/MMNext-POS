-- Migration 031: POS standards UI wiring — terminal id + cash shift link +
-- loyalty points on sales (split tenders persist as one Payments row per
-- tender, so the payment-method breakdown needs no new table).
-- Idempotent: guarded column adds (same pattern as migration 030).

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'TerminalId') > 0, 'SELECT 1', 'ALTER TABLE `Sales` ADD COLUMN `TerminalId` VARCHAR(64) NULL'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'CashShiftId') > 0, 'SELECT 1', 'ALTER TABLE `Sales` ADD COLUMN `CashShiftId` INT NULL'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'LoyaltyPointsEarned') > 0, 'SELECT 1', 'ALTER TABLE `Sales` ADD COLUMN `LoyaltyPointsEarned` INT NOT NULL DEFAULT 0'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND COLUMN_NAME = 'LoyaltyPointsRedeemed') > 0, 'SELECT 1', 'ALTER TABLE `Sales` ADD COLUMN `LoyaltyPointsRedeemed` INT NOT NULL DEFAULT 0'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- Multi-terminal / per-shift Z-report lookups.
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND INDEX_NAME = 'IX_Sales_Terminal') > 0, 'SELECT 1', 'ALTER TABLE `Sales` ADD KEY `IX_Sales_Terminal` (`TenantId`, `TerminalId`, `SaleDate`)'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND INDEX_NAME = 'IX_Sales_CashShift') > 0, 'SELECT 1', 'ALTER TABLE `Sales` ADD KEY `IX_Sales_CashShift` (`TenantId`, `CashShiftId`)'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
