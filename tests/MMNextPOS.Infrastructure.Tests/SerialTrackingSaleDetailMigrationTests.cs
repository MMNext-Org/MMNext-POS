using System.IO;
using System.Text.RegularExpressions;
using MMNextPOS.Infrastructure;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    public sealed class SerialTrackingSaleDetailMigrationTests
    {
        [Fact]
        public void Migration026_AddsGuardedSaleDetailLinkWithoutBackfillingLegacyMovements()
        {
            const string resourceName = "MMNextPOS.Infrastructure.Migrations.026_SerialTrackingSaleDetailId.sql";
            using var stream = typeof(MigrationRunner).Assembly.GetManifestResourceStream(resourceName);

            Assert.NotNull(stream);
            using var reader = new StreamReader(stream!);
            var sql = reader.ReadToEnd();
            var normalizedSql = Regex.Replace(sql, @"\s+", " ").ToUpperInvariant();

            Assert.Contains(
                "FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SERIALTRACKINGS' AND COLUMN_NAME = 'SALEDETAILID') = 0, 'ALTER TABLE `SERIALTRACKINGS` ADD COLUMN `SALEDETAILID` INT NULL AFTER `REFERENCETYPE`', 'SELECT 1'))",
                normalizedSql);
            Assert.Contains(
                "FROM INFORMATION_SCHEMA.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SERIALTRACKINGS' AND INDEX_NAME = 'IX_SERIALTRACKINGS_SALEDETAILID') = 0, 'CREATE INDEX `IX_SERIALTRACKINGS_SALEDETAILID` ON `SERIALTRACKINGS` (`SALEDETAILID`)', 'SELECT 1'))",
                normalizedSql);
            Assert.Contains(
                "FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS WHERE CONSTRAINT_SCHEMA = DATABASE() AND TABLE_NAME = 'SERIALTRACKINGS' AND CONSTRAINT_NAME = 'FK_SERIALTRACKINGS_SALEDETAIL') = 0, 'ALTER TABLE `SERIALTRACKINGS` ADD CONSTRAINT `FK_SERIALTRACKINGS_SALEDETAIL` FOREIGN KEY (`SALEDETAILID`) REFERENCES `SALEDETAILS` (`ID`) ON DELETE RESTRICT', 'SELECT 1'))",
                normalizedSql);

            Assert.Equal(3, Regex.Matches(sql, @"PREPARE stmt FROM @sql;", RegexOptions.IgnoreCase).Count);
            Assert.Equal(3, Regex.Matches(sql, @"EXECUTE stmt;", RegexOptions.IgnoreCase).Count);
            Assert.Equal(3, Regex.Matches(sql, @"DEALLOCATE PREPARE stmt;", RegexOptions.IgnoreCase).Count);
            Assert.DoesNotContain("UPDATE SERIALTRACKINGS", normalizedSql);
        }
    }
}
