-- Migration 025: Offline sync outbox
-- Append-only event table: sale/stock/return writes enqueue an event
-- locally; a sync worker later pushes Pending events to the cloud.
-- (TenantId, EventId) is unique so re-enqueueing the same client event
-- is idempotent. Idempotent: CREATE TABLE IF NOT EXISTS.

CREATE TABLE IF NOT EXISTS `SyncOutboxEvents` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `TenantId` INT NOT NULL DEFAULT 1,
    `EventId` VARCHAR(64) NOT NULL,
    `EventType` VARCHAR(100) NOT NULL,
    `AggregateType` VARCHAR(100) NOT NULL,
    `AggregateId` INT NOT NULL,
    `PayloadJson` LONGTEXT NOT NULL,
    `Status` VARCHAR(20) NOT NULL DEFAULT 'Pending',
    `Attempts` INT NOT NULL DEFAULT 0,
    `NextAttemptAt` DATETIME NULL,
    `LastError` VARCHAR(1000) NULL,
    `SentAt` DATETIME NULL,
    `CreatedAt` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    `UpdatedAt` DATETIME NULL ON UPDATE CURRENT_TIMESTAMP,
    `CreatedBy` INT NULL,
    `UpdatedBy` INT NULL,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UQ_SyncOutboxEvents_Tenant_Event` (`TenantId`, `EventId`),
    KEY `IX_SyncOutboxEvents_TenantId` (`TenantId`),
    KEY `IX_SyncOutboxEvents_Pending` (`TenantId`, `Status`, `NextAttemptAt`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
