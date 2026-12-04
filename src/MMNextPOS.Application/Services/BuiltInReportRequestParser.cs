using System;
using System.Collections.Generic;
using System.Globalization;

namespace MMNextPOS.Application.Services
{
    public enum BuiltInReportKind
    {
        SaleReceipt,
        SaleInvoice,
        DailySaleSummary,
        PurchaseOrder,
        PurchaseReturn,
        ProfitLoss,
        StarReorder,
        SalesHistory
    }

    public sealed record BuiltInReportRequest(
        BuiltInReportKind Kind,
        int? SaleId,
        string? SaleReference,
    DateTime? ReportDate,
    int? PurchaseId = null,
    string? PurchaseReference = null,
    int? PurchaseReturnId = null,
    int? LocationId = null,
    DateTime? FromDate = null,
    DateTime? ToDate = null);

    /// <summary>
    /// ဒေတာပါဝင်သည့် ပံ့ပိုးထားသော အစီရင်ခံစာကုဒ်များကို ခွဲခြားပြီး လိုအပ်သော ထည့်သွင်းတန်ဖိုးများကို စစ်ဆေးသည်။
    /// </summary>
    public static class BuiltInReportRequestParser
    {
        public static bool TryResolveKind(string? reportCode, out BuiltInReportKind kind)
        {
            var normalizedCode = Normalize(reportCode);
            switch (normalizedCode)
            {
                case "SALERECEIPT":
                case "RPTSALERECEIPT":
                    kind = BuiltInReportKind.SaleReceipt;
                    return true;
                case "SALEINVOICE":
                case "RPTSALEINVOICE":
                    kind = BuiltInReportKind.SaleInvoice;
                    return true;
                case "DAILYSALESSUMMARY":
                case "DAILYSALESUMMARY":
                case "RPTDAILYSALESUMMARY":
                    kind = BuiltInReportKind.DailySaleSummary;
                    return true;
                case "PURCHASEORDER":
                case "RPTPURCHASEORDER":
                case "PURCHASEINVOICE":
                case "RPTPURCHASEINVOICE":
                    kind = BuiltInReportKind.PurchaseOrder;
                    return true;
                case "PURCHASERETURN":
                case "RPTPURCHASERETURN":
                case "PURCHASERETURNINVOICE":
                case "RPTPURCHASERETURNINVOICE":
                    kind = BuiltInReportKind.PurchaseReturn;
                    return true;
                case "PROFITLOSS":
                case "RPTPROFITLOSS":
                case "PROFITLOSSSTATEMENT":
                case "RPTPROFITLOSSSTATEMENT":
                    kind = BuiltInReportKind.ProfitLoss;
                    return true;
                case "SALEHISTORY":
                case "RPTSALEHISTORY":
                    kind = BuiltInReportKind.SalesHistory;
                    return true;
                case "STARREORDER":
                case "RPTSTARREORDER":
                case "REORDERLEVEL":
                case "RPTREORDERLEVEL":
                    kind = BuiltInReportKind.StarReorder;
                    return true;
                default:
                    kind = default;
                    return false;
            }
        }

        public static string? NormalizePurchaseReturnCode(string? reportCode)
        {
            return TryResolveKind(reportCode, out var kind) && kind == BuiltInReportKind.PurchaseReturn
                ? "PURCHASE_RETURN"
                : reportCode;
        }

        public static string? NormalizeStarReorderCode(string? reportCode)
        {
            return TryResolveKind(reportCode, out var kind) && kind == BuiltInReportKind.StarReorder
                ? "STAR_REORDER"
                : reportCode;
        }

        public static string? NormalizeSalesHistoryCode(string? reportCode)
        {
            return TryResolveKind(reportCode, out var kind) && kind == BuiltInReportKind.SalesHistory
                ? "SALE_HISTORY"
                : reportCode;
        }

        public static BuiltInReportRequest Parse(string reportCode, IReadOnlyDictionary<string, object> parameters)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(reportCode);
            ArgumentNullException.ThrowIfNull(parameters);

            if (!TryResolveKind(reportCode, out var kind))
            {
                throw new NotSupportedException($"No data-backed report is registered for code '{reportCode}'.");
            }

            if (kind == BuiltInReportKind.ProfitLoss)
            {
                var fromDate = ReadDate(parameters, "DateFrom", "FromDate");
                var toDate = ReadDate(parameters, "DateTo", "ToDate");
                if (!fromDate.HasValue || !toDate.HasValue)
                {
                    throw new ArgumentException("From and To dates are required for the profit and loss report.", nameof(parameters));
                }

                if (fromDate.Value.Date > toDate.Value.Date)
                {
                    throw new ArgumentException("The From date cannot be after the To date.", nameof(parameters));
                }

                return new BuiltInReportRequest(
                    kind,
                    null,
                    null,
                    null,
                    LocationId: ReadNonNegativeInteger(parameters, "LocationId"),
                    FromDate: fromDate.Value.Date,
                    ToDate: toDate.Value.Date);
            }

            if (kind == BuiltInReportKind.SalesHistory)
            {
                var fromDate = ReadDate(parameters, "DateFrom", "FromDate");
                var toDate = ReadDate(parameters, "DateTo", "ToDate");
                if (!fromDate.HasValue || !toDate.HasValue)
                {
                    throw new ArgumentException("From and To dates are required for the sales history report.", nameof(parameters));
                }

                if (fromDate.Value.Date > toDate.Value.Date)
                {
                    throw new ArgumentException("The From date cannot be after the To date.", nameof(parameters));
                }

                return new BuiltInReportRequest(
                    kind,
                    null,
                    null,
                    null,
                    FromDate: fromDate.Value.Date,
                    ToDate: toDate.Value.Date);
            }

            if (kind == BuiltInReportKind.StarReorder)
            {
                var asOfDate = ReadDate(parameters, "AsOfDate", "ReportDate", "Date");
                if (!asOfDate.HasValue)
                {
                    throw new ArgumentException("An as-of date is required for the reorder report.", nameof(parameters));
                }

                var locationId = ReadPositiveInteger(parameters, "LocationId");
                if (!locationId.HasValue)
                {
                    throw new ArgumentException("A positive location ID is required for the reorder report.", nameof(parameters));
                }

                return new BuiltInReportRequest(
                    kind,
                    null,
                    null,
                    asOfDate.Value.Date,
                    LocationId: locationId.Value);
            }

            if (kind == BuiltInReportKind.DailySaleSummary)
            {
                var reportDate = ReadDate(parameters, "ReportDate", "Date", "DateFrom");
                if (!reportDate.HasValue)
                {
                    throw new ArgumentException("A report date is required for the daily sales summary.", nameof(parameters));
                }

                return new BuiltInReportRequest(kind, null, null, reportDate.Value.Date);
            }

            if (kind == BuiltInReportKind.PurchaseOrder)
            {
                var purchaseId = ReadPositiveInteger(parameters, "EntityId", "PurchaseId", "Id");
                var purchaseReference = ReadText(parameters, "EntityCode", "PurchaseOrderNo", "PurchaseReference", "InvoiceNo");
                if (!purchaseId.HasValue && string.IsNullOrWhiteSpace(purchaseReference))
                {
                    throw new ArgumentException("A purchase order ID or purchase order number is required for this report.", nameof(parameters));
                }

                return new BuiltInReportRequest(kind, null, null, null, purchaseId, purchaseReference);
            }

            if (kind == BuiltInReportKind.PurchaseReturn)
            {
                var purchaseReturnId = ReadPositiveInteger(parameters, "PurchaseReturnId", "ReturnId", "EntityId", "Id");
                if (!purchaseReturnId.HasValue)
                {
                    throw new ArgumentException("ဝယ်ယူပြန်အပ်မှု အစီရင်ခံစာအတွက် အပေါင်းကိန်းဖြစ်သော ID လိုအပ်ပါသည်။", nameof(parameters));
                }

                return new BuiltInReportRequest(kind, null, null, null, PurchaseReturnId: purchaseReturnId);
            }

            var saleId = ReadPositiveInteger(parameters, "EntityId", "SaleId", "Id");
            var saleReference = ReadText(parameters, "EntityCode", "InvoiceNo", "SaleReference");
            if (!saleId.HasValue && string.IsNullOrWhiteSpace(saleReference))
            {
                throw new ArgumentException("A sale ID or invoice number is required for this report.", nameof(parameters));
            }

            return new BuiltInReportRequest(kind, saleId, saleReference, null);
        }

        private static string Normalize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var characters = new List<char>(value.Length);
            foreach (var character in value)
            {
                if (char.IsLetterOrDigit(character))
                {
                    characters.Add(char.ToUpperInvariant(character));
                }
            }

            return new string(characters.ToArray());
        }

        private static int? ReadPositiveInteger(IReadOnlyDictionary<string, object> parameters, params string[] keys)
        {
            var value = FindValue(parameters, keys);
            if (value == null)
            {
                return null;
            }

            var text = Convert.ToString(value, CultureInfo.InvariantCulture);
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)
            {
                var message = string.Equals(keys[0], "PurchaseReturnId", StringComparison.Ordinal)
                    ? "ဝယ်ယူပြန်အပ်မှု ID ကို အပေါင်းကိန်းဖြင့် ထည့်သွင်းရပါမည်။"
                    : $"Parameter '{keys[0]}' must be a positive integer.";
                throw new ArgumentException(message, nameof(parameters));
            }

            return parsed;
        }

        private static string? ReadText(IReadOnlyDictionary<string, object> parameters, params string[] keys)
        {
            var value = FindValue(parameters, keys);
            var text = Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }

        private static int ReadNonNegativeInteger(IReadOnlyDictionary<string, object> parameters, params string[] keys)
        {
            var value = FindValue(parameters, keys);
            if (value == null)
            {
                return 0;
            }

            var text = Convert.ToString(value, CultureInfo.InvariantCulture);
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) || parsed < 0)
            {
                throw new ArgumentException($"Parameter '{keys[0]}' must be a non-negative integer.", nameof(parameters));
            }

            return parsed;
        }

        private static DateTime? ReadDate(IReadOnlyDictionary<string, object> parameters, params string[] keys)
        {
            var value = FindValue(parameters, keys);
            if (value == null)
            {
                return null;
            }

            if (value is DateTimeOffset dateTimeOffset)
            {
                return dateTimeOffset.UtcDateTime.Date;
            }

            if (value is DateTime dateTime)
            {
                return dateTime;
            }

            if (value is DateOnly dateOnly)
            {
                return dateOnly.ToDateTime(TimeOnly.MinValue);
            }

            var text = Convert.ToString(value, CultureInfo.InvariantCulture);
            if (HasExplicitTimeZone(text))
            {
                if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsedOffset))
                {
                    return parsedOffset.UtcDateTime.Date;
                }

                throw new ArgumentException($"Parameter '{keys[0]}' must be a valid date.", nameof(parameters));
            }

            if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsed))
            {
                return parsed;
            }

            throw new ArgumentException($"Parameter '{keys[0]}' must be a valid date.", nameof(parameters));
        }

        private static bool HasExplicitTimeZone(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            var value = text.Trim();
            if (value.EndsWith("Z", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var timeSeparator = value.IndexOf('T');
            if (timeSeparator < 0)
            {
                timeSeparator = value.IndexOf('t');
            }

            if (timeSeparator < 0)
            {
                timeSeparator = value.IndexOf(' ');
            }

            if (timeSeparator < 0)
            {
                return false;
            }

            var offsetStart = Math.Max(value.LastIndexOf('+'), value.LastIndexOf('-'));
            if (offsetStart <= timeSeparator || offsetStart == value.Length - 1)
            {
                return false;
            }

            var offsetDigits = 0;
            for (var index = offsetStart + 1; index < value.Length; index++)
            {
                if (char.IsDigit(value[index]))
                {
                    offsetDigits++;
                    continue;
                }

                if (value[index] != ':')
                {
                    return false;
                }
            }

            return offsetDigits is 2 or 4;
        }

        private static object? FindValue(IReadOnlyDictionary<string, object> parameters, params string[] keys)
        {
            foreach (var key in keys)
            {
                foreach (var parameter in parameters)
                {
                    if (string.Equals(parameter.Key, key, StringComparison.OrdinalIgnoreCase))
                    {
                        return parameter.Value;
                    }
                }
            }

            return null;
        }
    }
}
