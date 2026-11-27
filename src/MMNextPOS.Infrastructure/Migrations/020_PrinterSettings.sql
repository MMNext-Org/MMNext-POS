-- Migration: 020_PrinterSettings
-- Description: Add PrinterSettings table for per-document print routing (receipt, invoice,
-- voucher, label, report). Stores the target Windows printer, paper geometry, character
-- width and cash-drawer/cut behaviour so printing is configurable without recompiling.
--
-- Idempotent: CREATE TABLE IF NOT EXISTS plus INFORMATION_SCHEMA-guarded column adds so the
-- script can be re-run safely against a partially upgraded schema. PREPARE statements must
-- not contain trailing semicolons (MySQL 8).

CREATE TABLE IF NOT EXISTS PrinterSettings (
    Id INT NOT NULL AUTO_INCREMENT,
    Code VARCHAR(50) NOT NULL,
    Name VARCHAR(150) NOT NULL,
    Description VARCHAR(500) NULL,
    PrinterName VARCHAR(200) NOT NULL,
    DocumentType VARCHAR(20) NOT NULL DEFAULT 'Receipt',
    PaperSize VARCHAR(20) NOT NULL DEFAULT '80mm',
    PaperWidthMm INT NOT NULL DEFAULT 80,
    Copies INT NOT NULL DEFAULT 1,
    CharactersPerLine INT NOT NULL DEFAULT 42,
    OpenCashDrawer TINYINT(1) NOT NULL DEFAULT 1,
    AutoCut TINYINT(1) NOT NULL DEFAULT 1,
    IsDefault TINYINT(1) NOT NULL DEFAULT 0,
    IsActive TINYINT(1) NOT NULL DEFAULT 1,
    CreatedBy INT NULL,
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedBy INT NULL,
    UpdatedAt DATETIME NULL,
    IsDeleted TINYINT(1) NOT NULL DEFAULT 0,
    PRIMARY KEY (Id),
    UNIQUE KEY UQ_PrinterSettings_Code (Code),
    KEY IX_PrinterSettings_DocumentType (DocumentType, IsActive)
) ENGINE=InnoDB;

-- ============================================================
-- Guarded column adds (covers databases created before this
-- migration added the defaults above).
-- ============================================================

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PrinterSettings' AND COLUMN_NAME = 'PrinterName') > 0, 'SELECT 1', 'ALTER TABLE PrinterSettings ADD COLUMN PrinterName VARCHAR(200) NOT NULL'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PrinterSettings' AND COLUMN_NAME = 'DocumentType') > 0, 'SELECT 1', 'ALTER TABLE PrinterSettings ADD COLUMN DocumentType VARCHAR(20) NOT NULL DEFAULT ''Receipt'''));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PrinterSettings' AND COLUMN_NAME = 'PaperSize') > 0, 'SELECT 1', 'ALTER TABLE PrinterSettings ADD COLUMN PaperSize VARCHAR(20) NOT NULL DEFAULT ''80mm'''));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PrinterSettings' AND COLUMN_NAME = 'PaperWidthMm') > 0, 'SELECT 1', 'ALTER TABLE PrinterSettings ADD COLUMN PaperWidthMm INT NOT NULL DEFAULT 80'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PrinterSettings' AND COLUMN_NAME = 'Copies') > 0, 'SELECT 1', 'ALTER TABLE PrinterSettings ADD COLUMN Copies INT NOT NULL DEFAULT 1'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PrinterSettings' AND COLUMN_NAME = 'CharactersPerLine') > 0, 'SELECT 1', 'ALTER TABLE PrinterSettings ADD COLUMN CharactersPerLine INT NOT NULL DEFAULT 42'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PrinterSettings' AND COLUMN_NAME = 'OpenCashDrawer') > 0, 'SELECT 1', 'ALTER TABLE PrinterSettings ADD COLUMN OpenCashDrawer TINYINT(1) NOT NULL DEFAULT 1'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PrinterSettings' AND COLUMN_NAME = 'AutoCut') > 0, 'SELECT 1', 'ALTER TABLE PrinterSettings ADD COLUMN AutoCut TINYINT(1) NOT NULL DEFAULT 1'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PrinterSettings' AND COLUMN_NAME = 'IsDefault') > 0, 'SELECT 1', 'ALTER TABLE PrinterSettings ADD COLUMN IsDefault TINYINT(1) NOT NULL DEFAULT 0'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- Seed a sensible 80mm receipt default so the printing path has a target out of the box.
INSERT INTO PrinterSettings (Code, Name, Description, PrinterName, DocumentType, PaperSize, PaperWidthMm, Copies, CharactersPerLine, OpenCashDrawer, AutoCut, IsDefault, IsActive, CreatedAt, IsDeleted)
SELECT 'MAIN-RECEIPT', 'Main Receipt Printer', 'Default 80mm thermal receipt printer', 'Microsoft Print to PDF', 'Receipt', '80mm', 80, 1, 42, 1, 1, 1, 1, UTC_TIMESTAMP(), 0
FROM DUAL
WHERE NOT EXISTS (SELECT 1 FROM PrinterSettings WHERE Code = 'MAIN-RECEIPT');
