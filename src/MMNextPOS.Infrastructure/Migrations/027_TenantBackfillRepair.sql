-- Migration 027: Tenant backfill repair (QA 2026-12, findings C3/C4).
-- 022 added TenantId DEFAULT 1 to every business table but never aligned
-- Companies.TenantId with Companies.Id, so a pre-existing company whose
-- Id <> 1 would log into a tenant that owns none of its data, and multiple
-- pre-existing companies would all collapse into tenant 1.
-- This migration is idempotent and safe to re-run.

-- A company is its own tenant.
UPDATE `Companies` SET `TenantId` = `Id` WHERE `TenantId` <> `Id`;

-- Empty-string barcodes become NULL so the composite unique index from
-- 023 cannot fail on duplicate '' values (NULLs do not collide).
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Products' AND COLUMN_NAME = 'Barcode') = 0, 'SELECT 1', 'UPDATE `Products` SET `Barcode` = NULL WHERE `Barcode` = '''''));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- Repair NULL/0 TenantId values left by a partially-applied 022.

UPDATE `AppInfos` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Assemblies` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `AssemblyDetails` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `BackupSettings` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Categories` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `ChangeDateLogs` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `ClientUpdateRequests` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Currencies` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `CustomerOutstandings` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Customers` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `DashboardWidgets` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `DataMigrations` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `DeviceInfos` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `DeviceRequests` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Discounts` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `EmailSettings` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `ExpenseTypes` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Expenses` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Groups` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `InvoiceSequences` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Invoices` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `IssueHeaders` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `JournalVoucherDetails` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `JournalVouchers` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Languages` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `LicenseInfos` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `LinkedStocks` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Locations` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `MenuRoles` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `MobileClients` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `PCUpdates` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `PaymentVouchers` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Payments` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `PcClients` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `PrinterSettings` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Products` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `PurchaseDetails` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `PurchaseReceiptDetails` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `PurchaseReceipts` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `PurchaseReturnDetails` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `PurchaseReturns` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Purchases` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Registrations` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `RemoteWarehouses` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `ReportMenus` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `ReturnSequences` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Roles` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SaleDetails` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SalePriceHistories` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SaleReceiptDetails` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SaleReceipts` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SaleTempDetails` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SaleTemps` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Sales` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SalesReturnDetails` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SalesReturns` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SerialBatches` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SerialNumbers` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SerialTrackings` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `StarCashFlowReports` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `StarOutstandingReports` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `StarProfitLossReports` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `StarReorderReports` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `StarSalePriceTransfers` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `StarStockBalanceReports` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `StarStockTransferReceiveds` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `StockMovementDetails` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `StockMovements` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `StockTransferDetails` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `StockTransfers` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Subscriptions` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SuperAdminLogs` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SupplierOutstandings` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Suppliers` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `SystemSettings` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Taxes` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Themes` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Units` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `UserRoles` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `Users` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;
UPDATE `VerificationCodes` SET `TenantId` = 1 WHERE `TenantId` IS NULL OR `TenantId` = 0;

-- Sales invoice numbers: per-tenant lookup index (unique enforcement is
-- left to the sequence generator; a hard unique index could fail on
-- legacy duplicates, so this stays a plain index until data is audited).
SET @sql := (SELECT IF((SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND INDEX_NAME = 'IX_Sales_TenantId_InvoiceNo') > 0, 'SELECT 1', 'ALTER TABLE `Sales` ADD INDEX `IX_Sales_TenantId_InvoiceNo` (`TenantId`, `InvoiceNo`)'));
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
