-- Migration 024: Tenant provisioning - activation codes
-- One-time codes issued at tenant provisioning; only the SHA-256 hash is
-- stored. CodeHash is globally unique because activation happens before
-- the tenant is known (same reasoning as Users.Username in migration 023).
-- Idempotent: CREATE TABLE IF NOT EXISTS.

CREATE TABLE IF NOT EXISTS `TenantActivationCodes` (
    `Id` INT NOT NULL AUTO_INCREMENT,
    `TenantId` INT NOT NULL DEFAULT 1,
    `CodeHash` VARCHAR(64) NOT NULL,
    `Status` VARCHAR(20) NOT NULL DEFAULT 'Pending',
    `ExpiresAt` DATETIME NOT NULL,
    `ActivatedAt` DATETIME NULL,
    `ActivatedDeviceId` VARCHAR(200) NULL,
    `CreatedAt` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    `UpdatedAt` DATETIME NULL ON UPDATE CURRENT_TIMESTAMP,
    `CreatedBy` INT NULL,
    `UpdatedBy` INT NULL,
    `IsDeleted` TINYINT(1) NOT NULL DEFAULT 0,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UQ_TenantActivationCodes_CodeHash` (`CodeHash`),
    KEY `IX_TenantActivationCodes_TenantId` (`TenantId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
