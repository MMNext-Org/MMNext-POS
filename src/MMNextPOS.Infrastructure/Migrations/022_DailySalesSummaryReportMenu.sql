-- Migration: 022_DailySalesSummaryReportMenu
-- Description: Register the data-backed Daily Sales Summary report and its sales-role access.
-- This migration is tested only against disposable MySQL in this task.

INSERT IGNORE INTO ReportMenus
    (Code, Name, ParentCode, FormName, AssemblyName, IconName, DisplayOrder, IsVisible, IsReport, ReportFileName, Description, CreatedAt, UpdatedAt)
VALUES
    ('DAILY_SALE_SUMMARY', 'Daily Sales Summary', 'SALES', '', '', 'summary', 35, 1, 1, '',
     'Daily sales, receipts, returns, and balances for a selected date', UTC_TIMESTAMP(), UTC_TIMESTAMP());

INSERT IGNORE INTO MenuRoles
    (RoleId, MenuCode, CanView, CanCreate, CanEdit, CanDelete, CanExport, CreatedAt, IsDeleted)
SELECT r.Id, 'DAILY_SALE_SUMMARY', 1, 1, 1, 1, 1, UTC_TIMESTAMP(), 0
FROM Roles r
WHERE r.Code = 'Admin';

INSERT IGNORE INTO MenuRoles
    (RoleId, MenuCode, CanView, CanCreate, CanEdit, CanDelete, CanExport, CreatedAt, IsDeleted)
SELECT r.Id, 'DAILY_SALE_SUMMARY', 1, 0, 0, 0, 1, UTC_TIMESTAMP(), 0
FROM Roles r
WHERE r.Code = 'Manager';

INSERT IGNORE INTO MenuRoles
    (RoleId, MenuCode, CanView, CanCreate, CanEdit, CanDelete, CanExport, CreatedAt, IsDeleted)
SELECT r.Id, 'DAILY_SALE_SUMMARY', 1, 0, 0, 0, 0, UTC_TIMESTAMP(), 0
FROM Roles r
WHERE r.Code = 'Cashier';
