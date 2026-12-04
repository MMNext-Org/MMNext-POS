-- Migration: 024_RecurringExpenses
-- Description: Add recurring expense templates and uniquely traceable generated occurrences.

CREATE TABLE IF NOT EXISTS RecurringExpenseTemplates (
    Id INT AUTO_INCREMENT PRIMARY KEY,
    TemplateName VARCHAR(100) NOT NULL,
    ExpenseTypeId INT NOT NULL,
    Amount DECIMAL(18,2) NOT NULL,
    PaymentMethod VARCHAR(50) NOT NULL DEFAULT 'Cash',
    Frequency VARCHAR(20) NOT NULL,
    StartDate DATE NOT NULL,
    NextDueDate DATE NOT NULL,
    EndDate DATE NULL,
    DayOfMonth TINYINT UNSIGNED NOT NULL DEFAULT 1,
    LocationId INT NULL,
    VendorId INT NULL,
    Description VARCHAR(500) NULL,
    Notes VARCHAR(500) NULL,
    IsActive BOOLEAN NOT NULL DEFAULT 1,
    CreatedByUserId INT NULL,
    CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt DATETIME DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    CreatedBy INT NULL,
    UpdatedBy INT NULL,
    IsDeleted BOOLEAN NOT NULL DEFAULT 0,
    INDEX IX_RecurringExpenseTemplates_Due (IsDeleted, IsActive, NextDueDate),
    CONSTRAINT FK_RecurringExpenseTemplates_ExpenseType FOREIGN KEY (ExpenseTypeId) REFERENCES ExpenseTypes(Id) ON DELETE RESTRICT,
    CONSTRAINT FK_RecurringExpenseTemplates_Vendor FOREIGN KEY (VendorId) REFERENCES Suppliers(Id) ON DELETE SET NULL,
    CONSTRAINT FK_RecurringExpenseTemplates_Location FOREIGN KEY (LocationId) REFERENCES Locations(Id) ON DELETE SET NULL
) ENGINE=InnoDB;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Expenses' AND COLUMN_NAME = 'RecurringExpenseTemplateId') = 0,
    'ALTER TABLE `Expenses` ADD COLUMN `RecurringExpenseTemplateId` INT NULL',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Expenses' AND COLUMN_NAME = 'RecurrenceDate') = 0,
    'ALTER TABLE `Expenses` ADD COLUMN `RecurrenceDate` DATE NULL',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Expenses' AND INDEX_NAME = 'UX_Expenses_RecurringOccurrence') = 0,
    'CREATE UNIQUE INDEX `UX_Expenses_RecurringOccurrence` ON `Expenses` (`RecurringExpenseTemplateId`, `RecurrenceDate`)',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS WHERE CONSTRAINT_SCHEMA = DATABASE() AND TABLE_NAME = 'Expenses' AND CONSTRAINT_NAME = 'FK_Expenses_RecurringTemplate') = 0,
    'ALTER TABLE `Expenses` ADD CONSTRAINT `FK_Expenses_RecurringTemplate` FOREIGN KEY (`RecurringExpenseTemplateId`) REFERENCES `RecurringExpenseTemplates` (`Id`) ON DELETE SET NULL',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
