using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Resolves CSV header positions without relying on column order; columns are required unless explicitly marked optional.
    /// </summary>
    public static class CsvImportHeader
    {
        public static int[] MapColumns(IReadOnlyList<string> header, params string[][] aliasesByColumn)
        {
            return MapColumns(header, Array.Empty<int>(), aliasesByColumn);
        }

        /// <summary>
        /// Resolves mapped columns, returning -1 for an absent optional column. Duplicate matching headers still fail.
        /// </summary>
        public static int[] MapColumns(
            IReadOnlyList<string> header,
            IReadOnlyCollection<int> optionalColumnIndexes,
            params string[][] aliasesByColumn)
        {
            ArgumentNullException.ThrowIfNull(header);
            ArgumentNullException.ThrowIfNull(optionalColumnIndexes);
            ArgumentNullException.ThrowIfNull(aliasesByColumn);
            if (aliasesByColumn.Length == 0)
            {
                throw new ArgumentException("At least one mapped column must be supplied.", nameof(aliasesByColumn));
            }

            var optionalColumns = new HashSet<int>(optionalColumnIndexes);
            if (optionalColumns.Any(index => index < 0 || index >= aliasesByColumn.Length))
            {
                throw new ArgumentOutOfRangeException(nameof(optionalColumnIndexes), "Optional indexes must refer to mapped columns.");
            }

            var headerIndexes = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            for (var index = 0; index < header.Count; index++)
            {
                var normalizedName = Normalize(header[index]);
                if (normalizedName.Length == 0)
                {
                    continue;
                }

                if (!headerIndexes.TryGetValue(normalizedName, out var indexes))
                {
                    indexes = new List<int>();
                    headerIndexes.Add(normalizedName, indexes);
                }

                indexes.Add(index);
            }

            var mappedIndexes = new int[aliasesByColumn.Length];
            for (var columnIndex = 0; columnIndex < aliasesByColumn.Length; columnIndex++)
            {
                var aliases = aliasesByColumn[columnIndex];
                if (aliases is null || aliases.Length == 0 || aliases.All(string.IsNullOrWhiteSpace))
                {
                    throw new ArgumentException("Each column must have at least one non-empty header alias.", nameof(aliasesByColumn));
                }

                var matchingIndexes = new HashSet<int>();
                foreach (var alias in aliases)
                {
                    var normalizedAlias = Normalize(alias);
                    if (normalizedAlias.Length > 0 && headerIndexes.TryGetValue(normalizedAlias, out var indexes))
                    {
                        matchingIndexes.UnionWith(indexes);
                    }
                }

                var displayName = aliases.First(alias => !string.IsNullOrWhiteSpace(alias));
                if (matchingIndexes.Count == 0)
                {
                    if (optionalColumns.Contains(columnIndex))
                    {
                        mappedIndexes[columnIndex] = -1;
                        continue;
                    }

                    throw new FormatException($"CSV header is missing required column '{displayName}'.");
                }

                if (matchingIndexes.Count > 1)
                {
                    throw new FormatException($"CSV header contains multiple columns matching '{displayName}'.");
                }

                mappedIndexes[columnIndex] = matchingIndexes.Single();
            }

            return mappedIndexes;
        }

        /// <summary>Recognizes a one-cell header only when it exactly matches one of the supplied aliases.</summary>
        public static bool IsSingleColumnHeader(IReadOnlyList<string> record, params string[] aliases)
        {
            ArgumentNullException.ThrowIfNull(record);
            ArgumentNullException.ThrowIfNull(aliases);
            if (record.Count != 1)
            {
                return false;
            }

            return ContainsAnyHeaderAlias(record, aliases);
        }

        /// <summary>Recognizes customer headers without mistaking a header-like first customer name for a header.</summary>
        public static bool IsCustomerHeader(IReadOnlyList<string> record)
        {
            ArgumentNullException.ThrowIfNull(record);
            string[] customerHeaderAliases =
            {
                "Name", "Customer Name", "Code", "Supplier Code",
                "Phone", "Phone Number", "Mobile", "Mobile Number",
                "Email", "Email Address", "Notes"
            };

            var isTwoColumnNameAndContactHeader = record.Count == 2
                && (MatchesHeaderAlias(record[0], "Name", "Customer Name")
                    && MatchesHeaderAlias(record[1], "Phone", "Phone Number", "Mobile", "Mobile Number", "Email", "Email Address")
                    || MatchesHeaderAlias(record[1], "Name", "Customer Name")
                    && MatchesHeaderAlias(record[0], "Phone", "Phone Number", "Mobile", "Mobile Number", "Email", "Email Address"));

            return IsSingleColumnHeader(record, "Name", "Customer Name") ||
                isTwoColumnNameAndContactHeader ||
                ContainsMultipleHeaderAliasCells(record, customerHeaderAliases);
        }

        /// <summary>Identifies a two-column customer header that cannot be imported without losing its Notes field.</summary>
        public static bool IsUnsupportedCustomerNotesHeader(IReadOnlyList<string> record)
        {
            ArgumentNullException.ThrowIfNull(record);
            return record.Count == 2
                && (MatchesHeaderAlias(record[0], "Name", "Customer Name") && MatchesHeaderAlias(record[1], "Notes")
                    || MatchesHeaderAlias(record[1], "Name", "Customer Name") && MatchesHeaderAlias(record[0], "Notes"));
        }

        /// <summary>Recognizes a supplier header only when both required code and name columns are labeled.</summary>
        public static bool IsSupplierHeader(IReadOnlyList<string> record)
        {
            ArgumentNullException.ThrowIfNull(record);
            return ContainsAnyHeaderAlias(record, "Code", "Supplier Code")
                && ContainsAnyHeaderAlias(record, "Name", "Supplier Name");
        }

        private static bool MatchesHeaderAlias(string value, params string[] aliases)
        {
            var normalizedValue = Normalize(value);
            return normalizedValue.Length > 0 && aliases.Any(alias => Normalize(alias) == normalizedValue);
        }

        private static bool ContainsMultipleHeaderAliasCells(IReadOnlyList<string> record, string[] aliases)
        {
            var matchingCellCount = 0;
            for (var index = 1; index < record.Count; index++)
            {
                var normalizedValue = Normalize(record[index]);
                if (normalizedValue.Length > 0 && aliases.Any(alias => Normalize(alias) == normalizedValue))
                {
                    matchingCellCount++;
                    if (matchingCellCount >= 2)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Recognizes an exact header alias in any cell except the first cell.</summary>
        public static bool ContainsAnyHeaderAliasAfterFirstColumn(IReadOnlyList<string> record, params string[] aliases)
        {
            ArgumentNullException.ThrowIfNull(record);
            ArgumentNullException.ThrowIfNull(aliases);

            for (var index = 1; index < record.Count; index++)
            {
                var normalizedValue = Normalize(record[index]);
                if (normalizedValue.Length > 0 && aliases.Any(alias => Normalize(alias) == normalizedValue))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Recognizes a header when any cell exactly matches a supplied alias after normalization.</summary>
        public static bool ContainsAnyHeaderAlias(IReadOnlyList<string> record, params string[] aliases)
        {
            ArgumentNullException.ThrowIfNull(record);
            ArgumentNullException.ThrowIfNull(aliases);

            return record.Any(value =>
            {
                var normalizedValue = Normalize(value);
                return normalizedValue.Length > 0 && aliases.Any(alias => Normalize(alias) == normalizedValue);
            });
        }

        /// <summary>Returns an optional CSV cell, or an empty string when its header/cell is absent.</summary>
        public static string GetOptionalFieldValue(IReadOnlyList<string> fields, int columnIndex)
        {
            ArgumentNullException.ThrowIfNull(fields);
            return columnIndex < 0 || columnIndex >= fields.Count ? string.Empty : fields[columnIndex];
        }

        private static string Normalize(string value)
        {
            var normalized = new StringBuilder(value.Length);
            foreach (var character in value)
            {
                if (char.IsLetterOrDigit(character))
                {
                    normalized.Append(char.ToUpperInvariant(character));
                }
            }

            return normalized.ToString();
        }
    }
}
