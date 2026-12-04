-- Migration 026: Link sold serial movements to their exact sale details.
-- Historical movements remain NULL because ReferenceId identifies only the sale header.

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS
     WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SerialTrackings' AND COLUMN_NAME = 'SaleDetailId') = 0,
    'ALTER TABLE `SerialTrackings` ADD COLUMN `SaleDetailId` INT NULL AFTER `ReferenceType`',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS
     WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SerialTrackings' AND INDEX_NAME = 'IX_SerialTrackings_SaleDetailId') = 0,
    'CREATE INDEX `IX_SerialTrackings_SaleDetailId` ON `SerialTrackings` (`SaleDetailId`)',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS
     WHERE CONSTRAINT_SCHEMA = DATABASE() AND TABLE_NAME = 'SerialTrackings' AND CONSTRAINT_NAME = 'FK_SerialTrackings_SaleDetail') = 0,
    'ALTER TABLE `SerialTrackings` ADD CONSTRAINT `FK_SerialTrackings_SaleDetail` FOREIGN KEY (`SaleDetailId`) REFERENCES `SaleDetails` (`Id`) ON DELETE RESTRICT',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
