using System;
using System.Collections.Generic;
using System.Text;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Parses comma-separated records with quoted fields, escaped quotes, and embedded line breaks.
    /// </summary>
    public static class CsvRecordParser
    {
        public static IReadOnlyList<IReadOnlyList<string>> Parse(string csv)
        {
            ArgumentNullException.ThrowIfNull(csv);

            var records = new List<IReadOnlyList<string>>();
            var fields = new List<string>();
            var field = new StringBuilder();
            var index = csv.Length > 0 && csv[0] == '\uFEFF' ? 1 : 0;
            var recordNumber = 1;
            var inQuotedField = false;
            var closingQuoteSeen = false;
            var atFieldStart = true;
            var recordTouched = false;

            for (; index < csv.Length; index++)
            {
                var current = csv[index];

                if (inQuotedField)
                {
                    if (current == '"')
                    {
                        if (index + 1 < csv.Length && csv[index + 1] == '"')
                        {
                            field.Append('"');
                            index++;
                        }
                        else
                        {
                            inQuotedField = false;
                            closingQuoteSeen = true;
                        }
                    }
                    else if (current == '\r' && index + 1 < csv.Length && csv[index + 1] == '\n')
                    {
                        field.Append("\r\n");
                        index++;
                    }
                    else
                    {
                        field.Append(current);
                    }

                    recordTouched = true;
                    continue;
                }

                if (closingQuoteSeen)
                {
                    if (current == ',')
                    {
                        fields.Add(field.ToString());
                        field.Clear();
                        atFieldStart = true;
                        closingQuoteSeen = false;
                        recordTouched = true;
                        continue;
                    }

                    if (current == '\r' || current == '\n')
                    {
                        fields.Add(field.ToString());
                        records.Add(fields.ToArray());
                        fields.Clear();
                        field.Clear();
                        atFieldStart = true;
                        closingQuoteSeen = false;
                        recordTouched = false;
                        if (current == '\r' && index + 1 < csv.Length && csv[index + 1] == '\n')
                        {
                            index++;
                        }

                        recordNumber++;
                        continue;
                    }

                    if (current == ' ' || current == '\t')
                    {
                        continue;
                    }

                    throw MalformedCsv(recordNumber, fields.Count + 1, "Unexpected content after a closing quote.");
                }

                if (atFieldStart && current == '"')
                {
                    inQuotedField = true;
                    atFieldStart = false;
                    recordTouched = true;
                    continue;
                }

                if (current == '"')
                {
                    throw MalformedCsv(recordNumber, fields.Count + 1, "A quote must begin a quoted field.");
                }

                if (current == ',')
                {
                    fields.Add(field.ToString());
                    field.Clear();
                    atFieldStart = true;
                    recordTouched = true;
                    continue;
                }

                if (current == '\r' || current == '\n')
                {
                    fields.Add(field.ToString());
                    records.Add(fields.ToArray());
                    fields.Clear();
                    field.Clear();
                    atFieldStart = true;
                    recordTouched = false;
                    if (current == '\r' && index + 1 < csv.Length && csv[index + 1] == '\n')
                    {
                        index++;
                    }

                    recordNumber++;
                    continue;
                }

                field.Append(current);
                atFieldStart = false;
                recordTouched = true;
            }

            if (inQuotedField)
            {
                throw MalformedCsv(recordNumber, fields.Count + 1, "A quoted field was not closed.");
            }

            if (recordTouched || fields.Count > 0 || closingQuoteSeen)
            {
                fields.Add(field.ToString());
                records.Add(fields.ToArray());
            }

            return records;
        }

        private static FormatException MalformedCsv(int recordNumber, int fieldNumber, string reason)
        {
            return new FormatException($"Malformed CSV at record {recordNumber}, field {fieldNumber}: {reason}");
        }
    }
}
