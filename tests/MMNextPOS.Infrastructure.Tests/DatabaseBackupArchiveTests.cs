using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using MMNextPOS.Infrastructure;

namespace MMNextPOS.Infrastructure.Tests;

public sealed class DatabaseBackupArchiveTests
{
    [Theory]
    [InlineData("TABLESPACE = `remote_space`")]
    [InlineData("ENCRYPTION = 'Y'")]
    [InlineData("DATA DIRECTORY = '/var/lib/mysql/data'")]
    [InlineData("INDEX DIRECTORY = '/var/lib/mysql/index'")]
    [InlineData("STORAGE DISK")]
    [InlineData("STORAGE MEMORY")]
    public void IsSafeCreateTableStatement_RejectsUnsupportedStorageOptions(string option)
    {
        var statement = $"CREATE TABLE `Probe` (`Id` INT NOT NULL) ENGINE=InnoDB {option}";

        Assert.False(DatabaseBackupArchive.IsSafeCreateTableStatement("Probe", statement));
    }

    [Theory]
    [InlineData("CREATE TABLE `Probe` (`Id` INT NOT NULL) ENGINE=MyISAM")]
    [InlineData("CREATE TABLE `Probe` (`Id` INT NOT NULL)")]
    [InlineData("CREATE TABLE `Probe` (`Id` INT NOT NULL) ENGINE=MyISAM COMMENT='ENGINE=InnoDB'")]
    [InlineData("CREATE TABLE `Probe` (`Id` INT NOT NULL) ENGINE=InnoDB /*!80000 ENGINE=MyISAM */")]
    public void IsSafeCreateTableStatement_RejectsMissingOrNonInnoDbEngine(string statement)
    {
        Assert.False(DatabaseBackupArchive.IsSafeCreateTableStatement("Probe", statement));
    }

    [Fact]
    public void IsSafeCreateTableStatement_IgnoresKeywordsInQuotedNamesValuesAndComments()
    {
        const string statement = "CREATE TABLE `Probe` (`ENCRYPTION` VARCHAR(80) DEFAULT 'TABLESPACE; DATA DIRECTORY', `STORAGE` VARCHAR(20)) ENGINE=InnoDB COMMENT='ENCRYPTION' /* TABLESPACE */";

        Assert.True(DatabaseBackupArchive.IsSafeCreateTableStatement("Probe", statement));
    }

    [Fact]
    public async Task ValidateAsync_RejectsInnoDbMetadataWhenCreateSqlUsesMyIsam()
    {
        var archivePath = Path.Combine(Path.GetTempPath(), $"MMNextPOS-{Guid.NewGuid():N}.zip");
        var dataBytes = Array.Empty<byte>();
        var schemaBytes = JsonSerializer.SerializeToUtf8Bytes(new BackupTableSchema
        {
            Name = "Probe",
            Engine = "InnoDB",
            CreateSql = "CREATE TABLE `Probe` (`Id` INT NOT NULL) ENGINE=MyISAM",
            Columns = { new BackupColumnSchema { Name = "Id" } }
        }, DatabaseBackupArchive.JsonOptions);
        var manifest = new BackupArchiveManifest
        {
            DatabaseName = "disposable-test",
            TableCount = 1,
            Tables =
            {
                new BackupArchiveTable
                {
                    Name = "Probe",
                    SchemaEntry = DatabaseBackupArchive.GetSchemaEntryName(0),
                    SchemaSha256 = Convert.ToHexString(SHA256.HashData(schemaBytes)),
                    DataEntry = DatabaseBackupArchive.GetDataEntryName(0),
                    DataSha256 = Convert.ToHexString(SHA256.HashData(dataBytes)),
                    RowCount = 0
                }
            }
        };

        try
        {
            using (var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create))
            {
                WriteEntry(archive, DatabaseBackupArchive.ManifestEntryName,
                    JsonSerializer.SerializeToUtf8Bytes(manifest, DatabaseBackupArchive.JsonOptions));
                WriteEntry(archive, DatabaseBackupArchive.GetSchemaEntryName(0), schemaBytes);
                WriteEntry(archive, DatabaseBackupArchive.GetDataEntryName(0), dataBytes);
            }

            var result = await DatabaseBackupArchive.ValidateAsync(archivePath);

            Assert.False(result.IsValid);
            Assert.Contains("schema", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (File.Exists(archivePath))
            {
                File.Delete(archivePath);
            }
        }
    }

    private static void WriteEntry(ZipArchive archive, string name, byte[] contents)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
        using var stream = entry.Open();
        stream.Write(contents, 0, contents.Length);
    }
}
