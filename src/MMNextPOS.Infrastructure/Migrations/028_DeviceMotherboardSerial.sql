-- Migration 028: Device motherboard serial hash
-- Keyless business registration records the device's motherboard and
-- HDD/SSD serials automatically (SHA-256 hashes only, never raw serials).
-- HardDiskSerial already exists; this adds MotherboardSerial and widens
-- both serial-hash columns to fit a 64-char hex hash comfortably.
-- Idempotent: table/column existence guarded via INFORMATION_SCHEMA.

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'DeviceInfos') = 0 OR (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'DeviceInfos' AND COLUMN_NAME = 'MotherboardSerial') > 0, 'SELECT 1', 'ALTER TABLE `DeviceInfos` ADD COLUMN `MotherboardSerial` VARCHAR(128) NULL'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'DeviceInfos') = 0 OR (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'DeviceInfos' AND COLUMN_NAME = 'HardDiskSerial' AND CHARACTER_MAXIMUM_LENGTH >= 128) > 0, 'SELECT 1', 'ALTER TABLE `DeviceInfos` MODIFY COLUMN `HardDiskSerial` VARCHAR(128) NULL'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
