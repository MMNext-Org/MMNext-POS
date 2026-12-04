using System.IO;
using System.Text.RegularExpressions;
using MMNextPOS.Infrastructure;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    public sealed class PurchaseReturnSourceDetailMigrationTests
    {
        [Fact]
        public void Migration025_UsesGuardedDdlWithoutBackfillingLegacyRows()
        {
            const string resourceName = "MMNextPOS.Infrastructure.Migrations.025_PurchaseReturnSourceDetailId.sql";
            using var stream = typeof(MigrationRunner).Assembly.GetManifestResourceStream(resourceName);

            Assert.NotNull(stream);
            using var reader = new StreamReader(stream!);
            var sql = reader.ReadToEnd();
            var normalizedSql = Regex.Replace(sql, @"\s+", " ").ToUpperInvariant();

            Assert.Contains(
                "FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PURCHASERETURNDETAILS' AND COLUMN_NAME = 'PURCHASEDETAILID') = 0, 'ALTER TABLE `PURCHASERETURNDETAILS` ADD COLUMN `PURCHASEDETAILID` INT NULL AFTER `PURCHASERETURNID`', 'SELECT 1'))",
                normalizedSql);
            Assert.Contains(
                "FROM INFORMATION_SCHEMA.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'PURCHASERETURNDETAILS' AND INDEX_NAME = 'IX_PURCHASERETURNDETAILS_PURCHASEDETAILID') = 0, 'CREATE INDEX `IX_PURCHASERETURNDETAILS_PURCHASEDETAILID` ON `PURCHASERETURNDETAILS` (`PURCHASEDETAILID`)', 'SELECT 1'))",
                normalizedSql);
            Assert.Contains(
                "FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS WHERE CONSTRAINT_SCHEMA = DATABASE() AND TABLE_NAME = 'PURCHASERETURNDETAILS' AND CONSTRAINT_NAME = 'FK_PURCHASERETURNDETAILS_PURCHASEDETAIL') = 0, 'ALTER TABLE `PURCHASERETURNDETAILS` ADD CONSTRAINT `FK_PURCHASERETURNDETAILS_PURCHASEDETAIL` FOREIGN KEY (`PURCHASEDETAILID`) REFERENCES `PURCHASEDETAILS` (`ID`) ON DELETE RESTRICT', 'SELECT 1'))",
                normalizedSql);

            Assert.Equal(3, Regex.Matches(sql, @"PREPARE stmt FROM @sql;", RegexOptions.IgnoreCase).Count);
            Assert.Equal(3, Regex.Matches(sql, @"EXECUTE stmt;", RegexOptions.IgnoreCase).Count);
            Assert.Equal(3, Regex.Matches(sql, @"DEALLOCATE PREPARE stmt;", RegexOptions.IgnoreCase).Count);
            Assert.DoesNotContain("UPDATE PURCHASERETURNDETAILS", normalizedSql);
        }
    }
}
