-- Migration: 021_EnsureUniqueSalesInvoiceNo
-- Description: Detect duplicate non-NULL Sales.InvoiceNo values before enforcing uniqueness.
-- NULL is intentionally excluded: MySQL unique indexes permit multiple legacy rows without an invoice number.
-- If duplicates exist, the temporary unique guard raises a Duplicate entry error containing an offending
-- invoice number before the Sales table is altered. To locate every affected row, run:
-- SELECT InvoiceNo, COUNT(*) AS DuplicateCount, GROUP_CONCAT(Id ORDER BY Id) AS SaleIds
-- FROM Sales WHERE InvoiceNo IS NOT NULL GROUP BY InvoiceNo HAVING COUNT(*) > 1;

DROP TEMPORARY TABLE IF EXISTS `_Migration021_DuplicateSalesInvoiceNo`;
CREATE TEMPORARY TABLE `_Migration021_DuplicateSalesInvoiceNo` (
    `InvoiceNo` VARCHAR(50) NOT NULL,
    UNIQUE KEY `UX_Migration021_DuplicateSalesInvoiceNo` (`InvoiceNo`)
) ENGINE=InnoDB;

-- Each existing duplicate group is inserted twice into a uniquely indexed temporary table.
-- This makes MySQL report the duplicate value while ensuring no Sales data is changed.
INSERT INTO `_Migration021_DuplicateSalesInvoiceNo` (`InvoiceNo`)
SELECT duplicate_groups.`InvoiceNo`
FROM (
    SELECT `InvoiceNo`
    FROM `Sales`
    WHERE `InvoiceNo` IS NOT NULL
    GROUP BY `InvoiceNo`
    HAVING COUNT(*) > 1
) AS duplicate_groups
CROSS JOIN (
    SELECT 1 AS `DuplicateCopy`
    UNION ALL
    SELECT 2 AS `DuplicateCopy`
) AS duplicate_copies;

DROP TEMPORARY TABLE IF EXISTS `_Migration021_DuplicateSalesInvoiceNo`;

SET @sql := (SELECT IF(
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS
     WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Sales' AND INDEX_NAME = 'UX_Sales_InvoiceNo') = 0,
    'CREATE UNIQUE INDEX `UX_Sales_InvoiceNo` ON `Sales` (`InvoiceNo`)',
    'SELECT 1'));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
