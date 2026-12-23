using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Myanmar mobile-money providers supported for per-sale payment QR codes
    /// (Phase C). Generation is local only: no merchant API is called and no
    /// payment is verified automatically. The cashier shows the QR, the
    /// customer pays in their own app, and the cashier manually confirms
    /// (see <see cref="PaymentQrSession"/>). Real merchant-API verification
    /// is a later step that needs Leo's merchant accounts.
    /// </summary>
    public enum PaymentQrProvider
    {
        KbzPay,
        WavePay
    }

    public enum PaymentQrSessionStatus
    {
        Pending,
        Confirmed,
        Cancelled,
        Expired
    }

    /// <summary>
    /// Merchant account configuration, bound from the "PaymentQr" section of
    /// appsettings.json. Account ids and names are placeholders until Leo
    /// completes KBZPay/WavePay merchant onboarding; while they are empty the
    /// service refuses to build a payload rather than show an unscannable QR.
    /// The Globally Unique Identifiers are placeholders too and must be
    /// replaced with the values each provider assigns during onboarding.
    /// </summary>
    public sealed class PaymentQrOptions
    {
        public const string SectionName = "PaymentQr";

        public string KbzMerchantAccountId { get; set; } = "";
        public string KbzMerchantName { get; set; } = "";
        public string KbzGloballyUniqueIdentifier { get; set; } = "com.kbzpay.merchant";
        public string WaveMerchantAccountId { get; set; } = "";
        public string WaveMerchantName { get; set; } = "";
        public string WaveGloballyUniqueIdentifier { get; set; } = "com.wavemoney.merchant";
        public string MerchantCity { get; set; } = "Yangon";
        public string MerchantCategoryCode { get; set; } = "0000";
        public string CountryCode { get; set; } = "MM";

        /// <summary>ISO 4217 numeric currency code; 104 = Myanmar kyat.</summary>
        public string CurrencyCode { get; set; } = "104";

        public int SessionExpiryMinutes { get; set; } = 15;
    }

    public sealed class PaymentQrResult
    {
        public PaymentQrResult(PaymentQrProvider provider, string payload, decimal amount, string invoiceRef)
        {
            Provider = provider;
            Payload = payload;
            Amount = amount;
            InvoiceRef = invoiceRef;
        }

        public PaymentQrProvider Provider { get; }
        public string Payload { get; }
        public decimal Amount { get; }
        public string InvoiceRef { get; }
    }

    /// <summary>
    /// One manual-confirm payment attempt for a sale. State machine:
    /// Pending -&gt; Confirmed (cashier saw the money arrive, optionally
    /// recording the provider transaction reference the customer shows),
    /// Pending -&gt; Cancelled, Pending -&gt; Expired (after the configured
    /// window; a fresh QR must be generated). Terminal states reject every
    /// further transition so a sale can never be double-confirmed.
    /// </summary>
    public sealed class PaymentQrSession
    {
        internal PaymentQrSession(PaymentQrResult qr, DateTimeOffset createdAt, TimeSpan expiry)
        {
            Qr = qr;
            CreatedAt = createdAt;
            ExpiresAt = createdAt.Add(expiry);
            Status = PaymentQrSessionStatus.Pending;
        }

        public PaymentQrResult Qr { get; }
        public DateTimeOffset CreatedAt { get; }
        public DateTimeOffset ExpiresAt { get; }
        public PaymentQrSessionStatus Status { get; private set; }
        public string? ConfirmedBy { get; private set; }
        public string? ProviderTransactionRef { get; private set; }
        public DateTimeOffset? ConfirmedAt { get; private set; }

        public bool IsExpiredAt(DateTimeOffset now)
            => Status == PaymentQrSessionStatus.Pending && now >= ExpiresAt;

        public void Confirm(string confirmedBy, string? providerTransactionRef, DateTimeOffset now)
        {
            if (string.IsNullOrWhiteSpace(confirmedBy))
            {
                throw new ArgumentException("Who confirmed the payment must be recorded.", nameof(confirmedBy));
            }

            EnsurePending(now);
            Status = PaymentQrSessionStatus.Confirmed;
            ConfirmedBy = confirmedBy.Trim();
            ProviderTransactionRef = string.IsNullOrWhiteSpace(providerTransactionRef)
                ? null
                : providerTransactionRef.Trim();
            ConfirmedAt = now;
        }

        public void Cancel(DateTimeOffset now)
        {
            EnsurePending(now);
            Status = PaymentQrSessionStatus.Cancelled;
        }

        private void EnsurePending(DateTimeOffset now)
        {
            if (Status != PaymentQrSessionStatus.Pending)
            {
                throw new InvalidOperationException($"Payment QR session is already {Status}.");
            }

            if (now >= ExpiresAt)
            {
                Status = PaymentQrSessionStatus.Expired;
                throw new InvalidOperationException(
                    "Payment QR session has expired; generate a fresh QR for this sale.");
            }
        }
    }

    public interface IPaymentQrService
    {
        bool IsConfigured(PaymentQrProvider provider);

        /// <summary>
        /// Builds an EMVCo merchant-presented QR payload carrying the exact
        /// sale amount and invoice reference. Throws when the provider's
        /// merchant account is not configured yet.
        /// </summary>
        PaymentQrResult BuildPayload(PaymentQrProvider provider, decimal amount, string invoiceRef);

        PaymentQrSession CreateSession(PaymentQrProvider provider, decimal amount, string invoiceRef);
    }

    /// <summary>
    /// EMVCo-style TLV payload builder (the format KBZPay/WavePay merchant QR
    /// codes use): 00 payload format, 01 point of initiation (12 = dynamic,
    /// amount embedded), 26 merchant account template, 52 category, 53
    /// currency, 54 amount, 58 country, 59 merchant name, 60 city, 62
    /// additional data (01 = invoice/bill reference), 63 CRC16-CCITT.
    /// </summary>
    public sealed class PaymentQrService : IPaymentQrService
    {
        private readonly PaymentQrOptions _options;
        private readonly Func<DateTimeOffset> _clock;

        public PaymentQrService(IOptions<PaymentQrOptions> options)
            : this(options, null)
        {
        }

        public PaymentQrService(IOptions<PaymentQrOptions> options, Func<DateTimeOffset>? clock)
        {
            _options = (options ?? throw new ArgumentNullException(nameof(options))).Value
                ?? new PaymentQrOptions();
            _clock = clock ?? (() => DateTimeOffset.UtcNow);
        }

        public bool IsConfigured(PaymentQrProvider provider)
        {
            var (accountId, merchantName, _) = AccountFor(provider);
            return !string.IsNullOrWhiteSpace(accountId) && !string.IsNullOrWhiteSpace(merchantName);
        }

        public PaymentQrResult BuildPayload(PaymentQrProvider provider, decimal amount, string invoiceRef)
        {
            if (amount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), "QR amount must be positive.");
            }

            if (decimal.Round(amount, 2) != amount)
            {
                throw new ArgumentException("QR amount must not have more than 2 decimal places.", nameof(amount));
            }

            var cleanRef = SanitizeInvoiceRef(invoiceRef);
            var (accountId, merchantName, gui) = AccountFor(provider);
            if (!IsConfigured(provider))
            {
                throw new InvalidOperationException(
                    $"{provider} merchant account is not configured. Set PaymentQr options " +
                    "from the merchant onboarding details before showing a payment QR.");
            }

            var merchantAccount = Tlv("00", gui.Trim()) + Tlv("01", accountId.Trim());
            var additionalData = Tlv("01", cleanRef);

            var payload = new StringBuilder();
            payload.Append(Tlv("00", "01"));
            payload.Append(Tlv("01", "12"));
            payload.Append(Tlv("26", merchantAccount));
            payload.Append(Tlv("52", Truncate(_options.MerchantCategoryCode, 4).PadLeft(4, '0')));
            payload.Append(Tlv("53", _options.CurrencyCode.Trim()));
            payload.Append(Tlv("54", amount.ToString("0.00", CultureInfo.InvariantCulture)));
            payload.Append(Tlv("58", _options.CountryCode.Trim().ToUpperInvariant()));
            payload.Append(Tlv("59", Truncate(merchantName.Trim(), 25)));
            payload.Append(Tlv("60", Truncate(_options.MerchantCity.Trim(), 15)));
            payload.Append(Tlv("62", additionalData));
            payload.Append("6304");
            payload.Append(ComputeCrc16(payload.ToString()).ToString("X4", CultureInfo.InvariantCulture));

            return new PaymentQrResult(provider, payload.ToString(), amount, cleanRef);
        }

        public PaymentQrSession CreateSession(PaymentQrProvider provider, decimal amount, string invoiceRef)
        {
            var qr = BuildPayload(provider, amount, invoiceRef);
            var expiry = TimeSpan.FromMinutes(Math.Max(1, _options.SessionExpiryMinutes));
            return new PaymentQrSession(qr, _clock(), expiry);
        }

        /// <summary>CRC16-CCITT (poly 0x1021, init 0xFFFF), as EMVCo requires.</summary>
        public static ushort ComputeCrc16(string value)
        {
            ushort crc = 0xFFFF;
            foreach (var b in Encoding.UTF8.GetBytes(value))
            {
                crc ^= (ushort)(b << 8);
                for (var i = 0; i < 8; i++)
                {
                    crc = (crc & 0x8000) != 0
                        ? (ushort)((crc << 1) ^ 0x1021)
                        : (ushort)(crc << 1);
                }
            }

            return crc;
        }

        /// <summary>
        /// Parses and CRC-verifies a payload built by this service. Returns
        /// the top-level TLV fields; throws <see cref="FormatException"/> on
        /// malformed input or checksum mismatch. Used by tests and by any
        /// future "scan to verify" tooling.
        /// </summary>
        public static IReadOnlyDictionary<string, string> ParsePayload(string payload)
        {
            if (string.IsNullOrWhiteSpace(payload) || payload.Length < 8)
            {
                throw new FormatException("QR payload is empty or too short.");
            }

            var crcField = payload.Substring(payload.Length - 8);
            if (!crcField.StartsWith("6304", StringComparison.Ordinal))
            {
                throw new FormatException("QR payload has no CRC field (63).");
            }

            var expected = crcField.Substring(4);
            var actual = ComputeCrc16(payload.Substring(0, payload.Length - 4))
                .ToString("X4", CultureInfo.InvariantCulture);
            if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException("QR payload CRC mismatch.");
            }

            var fields = new Dictionary<string, string>();
            var body = payload.Substring(0, payload.Length - 8);
            var pos = 0;
            while (pos < body.Length)
            {
                if (pos + 4 > body.Length
                    || !int.TryParse(body.Substring(pos + 2, 2), NumberStyles.None,
                        CultureInfo.InvariantCulture, out var length)
                    || pos + 4 + length > body.Length)
                {
                    throw new FormatException("QR payload has a malformed TLV field.");
                }

                fields[body.Substring(pos, 2)] = body.Substring(pos + 4, length);
                pos += 4 + length;
            }

            return fields;
        }

        private (string AccountId, string MerchantName, string Gui) AccountFor(PaymentQrProvider provider)
            => provider switch
            {
                PaymentQrProvider.KbzPay => (
                    _options.KbzMerchantAccountId ?? "",
                    _options.KbzMerchantName ?? "",
                    _options.KbzGloballyUniqueIdentifier ?? ""),
                PaymentQrProvider.WavePay => (
                    _options.WaveMerchantAccountId ?? "",
                    _options.WaveMerchantName ?? "",
                    _options.WaveGloballyUniqueIdentifier ?? ""),
                _ => throw new ArgumentOutOfRangeException(nameof(provider))
            };

        private static string SanitizeInvoiceRef(string invoiceRef)
        {
            if (string.IsNullOrWhiteSpace(invoiceRef))
            {
                throw new ArgumentException("Invoice reference is required.", nameof(invoiceRef));
            }

            var builder = new StringBuilder();
            foreach (var c in invoiceRef.Trim())
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '/')
                {
                    builder.Append(c);
                }
            }

            if (builder.Length == 0)
            {
                throw new ArgumentException(
                    "Invoice reference has no usable characters.", nameof(invoiceRef));
            }

            // EMVCo additional-data bill number is capped at 25 characters.
            return Truncate(builder.ToString(), 25);
        }

        private static string Tlv(string id, string value)
            => id + value.Length.ToString("D2", CultureInfo.InvariantCulture) + value;

        private static string Truncate(string value, int maxLength)
            => value.Length <= maxLength ? value : value.Substring(0, maxLength);
    }
}
