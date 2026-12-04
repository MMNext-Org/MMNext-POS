using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace MMNextPOS.Infrastructure
{
    internal static class DatabaseBackupArchive
    {
        internal const string FormatName = "MMNextPOS.MySqlBackup";
        internal const int FormatVersion = 1;
        internal const string ManifestEntryName = "manifest.json";
        private const int MaximumManifestBytes = 16 * 1024 * 1024;
        private const int MaximumSchemaBytes = 16 * 1024 * 1024;
        private const int MaximumSerializedRowCharacters = 256 * 1024 * 1024;

        internal static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            MaxDepth = 64
        };

        internal static async Task<DatabaseBackupValidationResult> ValidateAsync(
            string archivePath,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(archivePath))
            {
                return Invalid("Backup path is null or empty.");
            }

            if (!File.Exists(archivePath))
            {
                return Invalid($"Backup file does not exist: {archivePath}");
            }

            try
            {
                var fullPath = Path.GetFullPath(archivePath);
                var fileInfo = new FileInfo(fullPath);
                if (fileInfo.Length == 0)
                {
                    return Invalid("Backup file is empty.", fullPath, 0);
                }

                await using var fileStream = new FileStream(
                    fullPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 81920,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read, leaveOpen: true);
                return await ValidateArchiveAsync(archive, fullPath, fileInfo.Length, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                return Invalid($"Invalid backup archive: {exception.Message}", SafeFullPath(archivePath), SafeFileLength(archivePath));
            }
        }

        internal static async Task<DatabaseBackupValidationResult> ValidateArchiveAsync(
            ZipArchive archive,
            string archivePath,
            long fileSizeBytes,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var duplicateEntry = archive.Entries
                .GroupBy(entry => entry.FullName, StringComparer.Ordinal)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicateEntry != null)
            {
                return Invalid($"Backup archive contains duplicate entry '{duplicateEntry.Key}'.", archivePath, fileSizeBytes);
            }

            var manifestEntry = archive.GetEntry(ManifestEntryName);
            if (manifestEntry == null || manifestEntry.Length > MaximumManifestBytes)
            {
                return Invalid("Backup archive is missing a valid manifest.", archivePath, fileSizeBytes);
            }

            BackupArchiveManifest? manifest;
            await using (var manifestStream = manifestEntry.Open())
            {
                manifest = await JsonSerializer.DeserializeAsync<BackupArchiveManifest>(
                    manifestStream,
                    JsonOptions,
                    cancellationToken).ConfigureAwait(false);
            }

            if (manifest == null ||
                !string.Equals(manifest.Format, FormatName, StringComparison.Ordinal) ||
                manifest.Version != FormatVersion ||
                string.IsNullOrWhiteSpace(manifest.DatabaseName) ||
                manifest.Tables == null ||
                manifest.Tables.Count == 0 ||
                manifest.TableCount != manifest.Tables.Count)
            {
                return Invalid("Backup manifest is incomplete or uses an unsupported format.", archivePath, fileSizeBytes);
            }

            var tableNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var expectedEntries = new HashSet<string>(StringComparer.Ordinal) { ManifestEntryName };
            long validatedRows = 0;

            for (var index = 0; index < manifest.Tables.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var table = manifest.Tables[index];
                var expectedSchemaEntry = GetSchemaEntryName(index);
                var expectedDataEntry = GetDataEntryName(index);

                if (string.IsNullOrWhiteSpace(table.Name) ||
                    !tableNames.Add(table.Name) ||
                    !string.Equals(table.SchemaEntry, expectedSchemaEntry, StringComparison.Ordinal) ||
                    !string.Equals(table.DataEntry, expectedDataEntry, StringComparison.Ordinal) ||
                    table.RowCount < 0 ||
                    !IsSha256(table.SchemaSha256) ||
                    !IsSha256(table.DataSha256))
                {
                    return Invalid("Backup manifest contains an invalid table descriptor.", archivePath, fileSizeBytes);
                }

                expectedEntries.Add(expectedSchemaEntry);
                expectedEntries.Add(expectedDataEntry);
                var schemaEntry = archive.GetEntry(expectedSchemaEntry);
                var dataEntry = archive.GetEntry(expectedDataEntry);
                if (schemaEntry == null || dataEntry == null || schemaEntry.Length > MaximumSchemaBytes)
                {
                    return Invalid($"Backup archive is missing schema or data for table '{table.Name}'.", archivePath, fileSizeBytes);
                }

                var schemaBytes = await ReadEntryBytesAsync(schemaEntry, cancellationToken).ConfigureAwait(false);
                if (!HasMatchingHash(schemaBytes, table.SchemaSha256))
                {
                    return Invalid($"Backup schema checksum failed for table '{table.Name}'.", archivePath, fileSizeBytes);
                }

                var schema = JsonSerializer.Deserialize<BackupTableSchema>(schemaBytes, JsonOptions);
                if (schema == null ||
                    !string.Equals(schema.Name, table.Name, StringComparison.Ordinal) ||
                    !string.Equals(schema.Engine, "InnoDB", StringComparison.OrdinalIgnoreCase) ||
                    schema.Columns == null ||
                    schema.Columns.Count == 0 ||
                    !IsSafeCreateTableStatement(schema.Name, schema.CreateSql) ||
                    schema.Columns.Any(column => string.IsNullOrWhiteSpace(column.Name)) ||
                    schema.Columns.Select(column => column.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != schema.Columns.Count)
                {
                    return Invalid($"Backup schema is invalid for table '{table.Name}'.", archivePath, fileSizeBytes);
                }

                var rowCount = await ValidateDataEntryAsync(
                    dataEntry,
                    schema.Columns.Count,
                    table.Name,
                    table.DataSha256,
                    cancellationToken).ConfigureAwait(false);
                if (rowCount < 0 || rowCount != table.RowCount)
                {
                    return Invalid($"Backup data is incomplete for table '{table.Name}'.", archivePath, fileSizeBytes);
                }

                validatedRows = checked(validatedRows + rowCount);
            }

            if (archive.Entries.Count != expectedEntries.Count ||
                archive.Entries.Any(entry => !expectedEntries.Contains(entry.FullName)))
            {
                return Invalid("Backup archive contains unexpected entries.", archivePath, fileSizeBytes);
            }

            return new DatabaseBackupValidationResult
            {
                IsValid = true,
                FilePath = archivePath,
                FileSizeBytes = fileSizeBytes,
                DatabaseName = manifest.DatabaseName,
                TableCount = manifest.TableCount,
                RowCount = validatedRows
            };
        }

        internal static async Task<BackupArchiveManifest> ReadManifestAsync(
            ZipArchive archive,
            CancellationToken cancellationToken)
        {
            var manifestEntry = archive.GetEntry(ManifestEntryName)
                ?? throw new InvalidDataException("Backup archive is missing its manifest.");
            await using var stream = manifestEntry.Open();
            var manifest = await JsonSerializer.DeserializeAsync<BackupArchiveManifest>(
                stream,
                JsonOptions,
                cancellationToken).ConfigureAwait(false);
            return manifest ?? throw new InvalidDataException("Backup manifest is empty.");
        }

        internal static async Task<BackupTableSchema> ReadTableSchemaAsync(
            ZipArchive archive,
            BackupArchiveTable table,
            CancellationToken cancellationToken)
        {
            var entry = archive.GetEntry(table.SchemaEntry)
                ?? throw new InvalidDataException($"Missing schema for table '{table.Name}'.");
            var bytes = await ReadEntryBytesAsync(entry, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<BackupTableSchema>(bytes, JsonOptions)
                ?? throw new InvalidDataException($"Invalid schema for table '{table.Name}'.");
        }

        internal static async IAsyncEnumerable<BackupCell[]> ReadRowsAsync(
            ZipArchiveEntry dataEntry,
            int expectedColumnCount,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await using var entryStream = dataEntry.Open();
            using var reader = new StreamReader(
                entryStream,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
                detectEncodingFromByteOrderMarks: false,
                bufferSize: 81920,
                leaveOpen: true);

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line == null)
                {
                    yield break;
                }

                if (line.Length == 0 || line.Length > MaximumSerializedRowCharacters)
                {
                    throw new InvalidDataException("Backup row is empty or exceeds the supported row size.");
                }

                var row = JsonSerializer.Deserialize<BackupCell[]>(line, JsonOptions)
                    ?? throw new InvalidDataException("Backup contains an invalid row.");
                if (row.Length != expectedColumnCount)
                {
                    throw new InvalidDataException("Backup row does not match its schema.");
                }

                foreach (var cell in row)
                {
                    _ = DeserializeCell(cell);
                }

                yield return row;
            }
        }

        internal static string GetSchemaEntryName(int index) => $"schema/{index:D6}.json";
        internal static string GetDataEntryName(int index) => $"data/{index:D6}.ndjson";

        internal static byte[] SerializeCell(object? value)
        {
            return JsonSerializer.SerializeToUtf8Bytes(ToBackupCell(value), JsonOptions);
        }

        internal static BackupCell ToBackupCell(object? value)
        {
            if (value == null || value == DBNull.Value)
            {
                return new BackupCell { Kind = "null" };
            }

            return value switch
            {
                string text => new BackupCell { Kind = "string", Value = text },
                char character => new BackupCell { Kind = "string", Value = character.ToString() },
                byte[] bytes => new BackupCell { Kind = "binary", Value = Convert.ToBase64String(bytes) },
                bool boolean => new BackupCell { Kind = "boolean", Value = boolean ? "true" : "false" },
                sbyte number => new BackupCell { Kind = "sbyte", Value = number.ToString(CultureInfo.InvariantCulture) },
                byte number => new BackupCell { Kind = "byte", Value = number.ToString(CultureInfo.InvariantCulture) },
                short number => new BackupCell { Kind = "int16", Value = number.ToString(CultureInfo.InvariantCulture) },
                ushort number => new BackupCell { Kind = "uint16", Value = number.ToString(CultureInfo.InvariantCulture) },
                int number => new BackupCell { Kind = "int32", Value = number.ToString(CultureInfo.InvariantCulture) },
                uint number => new BackupCell { Kind = "uint32", Value = number.ToString(CultureInfo.InvariantCulture) },
                long number => new BackupCell { Kind = "int64", Value = number.ToString(CultureInfo.InvariantCulture) },
                ulong number => new BackupCell { Kind = "uint64", Value = number.ToString(CultureInfo.InvariantCulture) },
                decimal number => new BackupCell { Kind = "decimal", Value = number.ToString(CultureInfo.InvariantCulture) },
                float number => new BackupCell { Kind = "single", Value = number.ToString("R", CultureInfo.InvariantCulture) },
                double number => new BackupCell { Kind = "double", Value = number.ToString("R", CultureInfo.InvariantCulture) },
                DateTime dateTime => new BackupCell { Kind = "dateTime", Value = dateTime.ToString("O", CultureInfo.InvariantCulture) },
                DateTimeOffset dateTimeOffset => new BackupCell { Kind = "dateTimeOffset", Value = dateTimeOffset.ToString("O", CultureInfo.InvariantCulture) },
                DateOnly date => new BackupCell { Kind = "date", Value = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
                TimeSpan time => new BackupCell { Kind = "time", Value = time.ToString("c", CultureInfo.InvariantCulture) },
                Guid guid => new BackupCell { Kind = "guid", Value = guid.ToString("D", CultureInfo.InvariantCulture) },
                _ when value.GetType().Name == "MySqlDecimal" => new BackupCell
                {
                    Kind = "decimal",
                    Value = Convert.ToString(value, CultureInfo.InvariantCulture)
                },
                _ => throw new NotSupportedException($"MySQL value type '{value.GetType().FullName}' is not supported by the backup provider.")
            };
        }

        internal static object? DeserializeCell(BackupCell cell)
        {
            if (string.Equals(cell.Kind, "null", StringComparison.Ordinal))
            {
                if (cell.Value != null)
                {
                    throw new InvalidDataException("Null backup value must not carry data.");
                }
                return null;
            }

            if (cell.Value == null)
            {
                throw new InvalidDataException("Non-null backup value is missing its data.");
            }

            var value = cell.Value;
            return cell.Kind switch
            {
                "string" => value,
                "binary" => Convert.FromBase64String(value),
                "boolean" => bool.Parse(value),
                "sbyte" => sbyte.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture),
                "byte" => byte.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture),
                "int16" => short.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture),
                "uint16" => ushort.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture),
                "int32" => int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture),
                "uint32" => uint.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture),
                "int64" => long.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture),
                "uint64" => ulong.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture),
                "decimal" => decimal.TryParse(value, NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var decimalValue)
                    ? decimalValue
                    : value,
                "single" => float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture),
                "double" => double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture),
                "dateTime" => DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                "dateTimeOffset" => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                "date" => DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                "time" => TimeSpan.ParseExact(value, "c", CultureInfo.InvariantCulture),
                "guid" => Guid.Parse(value),
                _ => throw new InvalidDataException($"Backup contains unsupported value type '{cell.Kind}'.")
            };
        }

        internal static string QuoteIdentifier(string identifier) => $"`{identifier.Replace("`", "``", StringComparison.Ordinal)}`";

        internal static string NormalizeCreateTableStatement(string statement)
        {
            return Regex.Replace(
                statement,
                @"\bAUTO_INCREMENT\s*=\s*\d+",
                "AUTO_INCREMENT=0",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        internal static bool IsSafeCreateTableStatement(string tableName, string? statement)
        {
            if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(statement))
            {
                return false;
            }

            var prefix = $"CREATE TABLE {QuoteIdentifier(tableName)}";
            if (!statement.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                (statement.Length > prefix.Length && !char.IsWhiteSpace(statement[prefix.Length]) && statement[prefix.Length] != '('))
            {
                return false;
            }

            var definition = statement[prefix.Length..].TrimStart();
            return definition.StartsWith('(') &&
                   !HasStatementSeparatorOutsideQuotes(statement) &&
                   !HasExecutableComment(statement) &&
                   !HasUnsupportedCreateTableOption(statement) &&
                   HasInnoDbEngineOption(statement, prefix.Length);
        }

        private static bool HasExecutableComment(string statement)
        {
            char quote = '\0';
            for (var index = 0; index < statement.Length; index++)
            {
                var character = statement[index];
                if (quote != '\0')
                {
                    if (character == '\\' && quote != '`' && index + 1 < statement.Length)
                    {
                        index++;
                        continue;
                    }

                    if (character == quote)
                    {
                        if (index + 1 < statement.Length && statement[index + 1] == quote)
                        {
                            index++;
                            continue;
                        }
                        quote = '\0';
                    }
                    continue;
                }

                if (character is '\'' or '"' or '`')
                {
                    quote = character;
                    continue;
                }

                if (character == '/' && index + 1 < statement.Length && statement[index + 1] == '*')
                {
                    if (index + 2 < statement.Length && statement[index + 2] == '!')
                    {
                        return true;
                    }

                    index += 2;
                    while (index + 1 < statement.Length && !(statement[index] == '*' && statement[index + 1] == '/'))
                    {
                        index++;
                    }
                    if (index + 1 < statement.Length)
                    {
                        index++;
                    }
                    continue;
                }

                if (character == '#' ||
                    (character == '-' && index + 1 < statement.Length && statement[index + 1] == '-' &&
                     (index + 2 >= statement.Length || char.IsWhiteSpace(statement[index + 2]))))
                {
                    while (index + 1 < statement.Length && statement[index + 1] is not '\r' and not '\n')
                    {
                        index++;
                    }
                }
            }

            return false;
        }

        private static bool HasUnsupportedCreateTableOption(string statement)
        {
            var tokens = new List<string>();
            char quote = '\0';
            for (var index = 0; index < statement.Length; index++)
            {
                var character = statement[index];
                if (quote != '\0')
                {
                    if (character == '\\' && quote != '`' && index + 1 < statement.Length)
                    {
                        index++;
                        continue;
                    }

                    if (character == quote)
                    {
                        if (index + 1 < statement.Length && statement[index + 1] == quote)
                        {
                            index++;
                            continue;
                        }
                        quote = '\0';
                    }
                    continue;
                }

                if (character is '\'' or '"' or '`')
                {
                    quote = character;
                    continue;
                }

                if (character == '/' && index + 1 < statement.Length && statement[index + 1] == '*')
                {
                    index += 2;
                    while (index + 1 < statement.Length && !(statement[index] == '*' && statement[index + 1] == '/'))
                    {
                        index++;
                    }
                    if (index + 1 < statement.Length)
                    {
                        index++;
                    }
                    continue;
                }

                if (character == '#' ||
                    (character == '-' && index + 1 < statement.Length && statement[index + 1] == '-' &&
                     (index + 2 >= statement.Length || char.IsWhiteSpace(statement[index + 2]))))
                {
                    while (index + 1 < statement.Length && statement[index + 1] is not '\r' and not '\n')
                    {
                        index++;
                    }
                    continue;
                }

                if (char.IsLetterOrDigit(character) || character == '_')
                {
                    var start = index;
                    while (index + 1 < statement.Length &&
                           (char.IsLetterOrDigit(statement[index + 1]) || statement[index + 1] == '_'))
                    {
                        index++;
                    }
                    tokens.Add(statement[start..(index + 1)].ToUpperInvariant());
                }
            }

            for (var index = 0; index < tokens.Count; index++)
            {
                var token = tokens[index];
                if (token is "TABLESPACE" or "ENCRYPTION")
                {
                    return true;
                }

                if (index + 1 < tokens.Count &&
                    (((token is "DATA" or "INDEX") && tokens[index + 1] == "DIRECTORY") ||
                     (token == "STORAGE" && (tokens[index + 1] == "DISK" || tokens[index + 1] == "MEMORY"))))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasInnoDbEngineOption(string statement, int definitionStart)
        {
            while (definitionStart < statement.Length && char.IsWhiteSpace(statement[definitionStart]))
            {
                definitionStart++;
            }

            if (definitionStart >= statement.Length || statement[definitionStart] != '(' ||
                !TryFindTableOptionsStart(statement, definitionStart, out var optionsStart))
            {
                return false;
            }

            var tokens = new List<string>();
            var parenthesisDepth = 0;
            char quote = '\0';
            for (var index = optionsStart; index < statement.Length; index++)
            {
                var character = statement[index];
                if (quote != '\0')
                {
                    if (character == '\\' && quote != '`' && index + 1 < statement.Length)
                    {
                        index++;
                        continue;
                    }

                    if (character == quote)
                    {
                        if (index + 1 < statement.Length && statement[index + 1] == quote)
                        {
                            index++;
                            continue;
                        }
                        quote = '\0';
                    }
                    continue;
                }

                if (character is '\'' or '"' or '`')
                {
                    quote = character;
                    continue;
                }

                if (character == '/' && index + 1 < statement.Length && statement[index + 1] == '*')
                {
                    index += 2;
                    while (index + 1 < statement.Length && !(statement[index] == '*' && statement[index + 1] == '/'))
                    {
                        index++;
                    }
                    if (index + 1 < statement.Length)
                    {
                        index++;
                    }
                    continue;
                }

                if (character == '#' ||
                    (character == '-' && index + 1 < statement.Length && statement[index + 1] == '-' &&
                     (index + 2 >= statement.Length || char.IsWhiteSpace(statement[index + 2]))))
                {
                    while (index + 1 < statement.Length && statement[index + 1] is not '\r' and not '\n')
                    {
                        index++;
                    }
                    continue;
                }

                if (character == '(')
                {
                    parenthesisDepth++;
                    continue;
                }

                if (character == ')')
                {
                    parenthesisDepth--;
                    continue;
                }

                if (parenthesisDepth == 0 && (char.IsLetterOrDigit(character) || character == '_'))
                {
                    var start = index;
                    while (index + 1 < statement.Length &&
                           (char.IsLetterOrDigit(statement[index + 1]) || statement[index + 1] == '_'))
                    {
                        index++;
                    }
                    tokens.Add(statement[start..(index + 1)].ToUpperInvariant());
                }
                else if (parenthesisDepth == 0 && character == '=')
                {
                    tokens.Add("=");
                }
            }

            var engineIndexes = tokens
                .Select((token, index) => (token, index))
                .Where(item => item.token == "ENGINE")
                .Select(item => item.index)
                .ToList();
            if (engineIndexes.Count != 1)
            {
                return false;
            }

            var valueIndex = engineIndexes[0] + 1;
            if (valueIndex < tokens.Count && tokens[valueIndex] == "=")
            {
                valueIndex++;
            }

            return valueIndex < tokens.Count && tokens[valueIndex] == "INNODB";
        }

        private static bool TryFindTableOptionsStart(string statement, int definitionStart, out int optionsStart)
        {
            var parenthesisDepth = 0;
            char quote = '\0';
            for (var index = definitionStart; index < statement.Length; index++)
            {
                var character = statement[index];
                if (quote != '\0')
                {
                    if (character == '\\' && quote != '`' && index + 1 < statement.Length)
                    {
                        index++;
                        continue;
                    }

                    if (character == quote)
                    {
                        if (index + 1 < statement.Length && statement[index + 1] == quote)
                        {
                            index++;
                            continue;
                        }
                        quote = '\0';
                    }
                    continue;
                }

                if (character is '\'' or '"' or '`')
                {
                    quote = character;
                    continue;
                }

                if (character == '/' && index + 1 < statement.Length && statement[index + 1] == '*')
                {
                    index += 2;
                    while (index + 1 < statement.Length && !(statement[index] == '*' && statement[index + 1] == '/'))
                    {
                        index++;
                    }
                    if (index + 1 < statement.Length)
                    {
                        index++;
                    }
                    continue;
                }

                if (character == '#' ||
                    (character == '-' && index + 1 < statement.Length && statement[index + 1] == '-' &&
                     (index + 2 >= statement.Length || char.IsWhiteSpace(statement[index + 2]))))
                {
                    while (index + 1 < statement.Length && statement[index + 1] is not '\r' and not '\n')
                    {
                        index++;
                    }
                    continue;
                }

                if (character == '(')
                {
                    parenthesisDepth++;
                }
                else if (character == ')')
                {
                    parenthesisDepth--;
                    if (parenthesisDepth == 0)
                    {
                        optionsStart = index + 1;
                        return true;
                    }
                }
            }

            optionsStart = 0;
            return false;
        }

        private static bool HasStatementSeparatorOutsideQuotes(string statement)
        {
            char quote = '\0';
            for (var index = 0; index < statement.Length; index++)
            {
                var character = statement[index];
                if (quote != '\0')
                {
                    if (character == '\\' && quote != '`' && index + 1 < statement.Length)
                    {
                        index++;
                        continue;
                    }

                    if (character == quote)
                    {
                        if (index + 1 < statement.Length && statement[index + 1] == quote)
                        {
                            index++;
                            continue;
                        }
                        quote = '\0';
                    }
                    continue;
                }

                if (character is '\'' or '"' or '`')
                {
                    quote = character;
                }
                else if (character == ';')
                {
                    return true;
                }
            }

            return quote != '\0';
        }

        private static async Task<long> ValidateDataEntryAsync(
            ZipArchiveEntry entry,
            int expectedColumnCount,
            string tableName,
            string expectedSha256,
            CancellationToken cancellationToken)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using var hashingStream = new HashingReadStream(entry.Open(), hash);
            using var reader = new StreamReader(
                hashingStream,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
                detectEncodingFromByteOrderMarks: false,
                bufferSize: 81920,
                leaveOpen: true);

            long rowCount = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line == null)
                {
                    break;
                }

                if (line.Length == 0 || line.Length > MaximumSerializedRowCharacters)
                {
                    throw new InvalidDataException($"Backup row is empty or too large in table '{tableName}'.");
                }

                var row = JsonSerializer.Deserialize<BackupCell[]>(line, JsonOptions)
                    ?? throw new InvalidDataException($"Backup contains an invalid row in table '{tableName}'.");
                if (row.Length != expectedColumnCount)
                {
                    throw new InvalidDataException($"Backup row does not match the schema for table '{tableName}'.");
                }

                foreach (var cell in row)
                {
                    _ = DeserializeCell(cell);
                }
                rowCount = checked(rowCount + 1);
            }

            var actualHash = Convert.ToHexString(hash.GetHashAndReset());
            if (!string.Equals(actualHash, expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Backup data checksum failed for table '{tableName}'.");
            }

            return rowCount;
        }

        private static async Task<byte[]> ReadEntryBytesAsync(ZipArchiveEntry entry, CancellationToken cancellationToken)
        {
            if (entry.Length > MaximumSchemaBytes)
            {
                throw new InvalidDataException("Backup metadata entry exceeds the supported size.");
            }

            await using var stream = entry.Open();
            using var memoryStream = new MemoryStream((int)Math.Min(entry.Length, int.MaxValue));
            await stream.CopyToAsync(memoryStream, cancellationToken).ConfigureAwait(false);
            return memoryStream.ToArray();
        }

        private static bool HasMatchingHash(byte[] bytes, string expectedHash)
        {
            var expected = Convert.FromHexString(expectedHash);
            var actual = SHA256.HashData(bytes);
            return CryptographicOperations.FixedTimeEquals(expected, actual);
        }

        private static bool IsSha256(string? hash)
        {
            if (hash == null || hash.Length != 64)
            {
                return false;
            }

            return hash.All(Uri.IsHexDigit);
        }

        private static DatabaseBackupValidationResult Invalid(string message, string? path = null, long size = 0)
        {
            return new DatabaseBackupValidationResult
            {
                IsValid = false,
                ErrorMessage = message,
                FilePath = path,
                FileSizeBytes = size
            };
        }

        private static string? SafeFullPath(string path)
        {
            try
            {
                return Path.GetFullPath(path);
            }
            catch
            {
                return null;
            }
        }

        private static long SafeFileLength(string path)
        {
            try
            {
                return new FileInfo(path).Length;
            }
            catch
            {
                return 0;
            }
        }

        private sealed class HashingReadStream : Stream
        {
            private readonly Stream _inner;
            private readonly IncrementalHash _hash;

            internal HashingReadStream(Stream inner, IncrementalHash hash)
            {
                _inner = inner;
                _hash = hash;
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                var read = _inner.Read(buffer, offset, count);
                if (read > 0)
                {
                    _hash.AppendData(buffer, offset, read);
                }
                return read;
            }

            public override int Read(Span<byte> buffer)
            {
                var read = _inner.Read(buffer);
                if (read > 0)
                {
                    _hash.AppendData(buffer[..read]);
                }
                return read;
            }

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                var read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read > 0)
                {
                    _hash.AppendData(buffer.Span[..read]);
                }
                return read;
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
            }

            public override void Flush() => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _inner.Dispose();
                }
                base.Dispose(disposing);
            }

            public override async ValueTask DisposeAsync()
            {
                await _inner.DisposeAsync().ConfigureAwait(false);
                await base.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    internal sealed class BackupArchiveManifest
    {
        public string Format { get; set; } = DatabaseBackupArchive.FormatName;
        public int Version { get; set; } = DatabaseBackupArchive.FormatVersion;
        public string DatabaseName { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        public int TableCount { get; set; }
        public List<BackupArchiveTable> Tables { get; set; } = new();
    }

    internal sealed class BackupArchiveTable
    {
        public string Name { get; set; } = string.Empty;
        public ulong? AutoIncrement { get; set; }
        public string SchemaEntry { get; set; } = string.Empty;
        public string SchemaSha256 { get; set; } = string.Empty;
        public string DataEntry { get; set; } = string.Empty;
        public string DataSha256 { get; set; } = string.Empty;
        public long RowCount { get; set; }
    }

    internal sealed class BackupTableSchema
    {
        public string Name { get; set; } = string.Empty;
        public string? Engine { get; set; }
        public string CreateSql { get; set; } = string.Empty;
        public List<BackupColumnSchema> Columns { get; set; } = new();
    }

    internal sealed class BackupColumnSchema
    {
        public string Name { get; set; } = string.Empty;
    }

    internal sealed class BackupCell
    {
        public string Kind { get; set; } = string.Empty;
        public string? Value { get; set; }
    }
}
