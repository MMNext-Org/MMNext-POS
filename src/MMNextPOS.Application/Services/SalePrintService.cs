using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Formats a completed sale as readable, printer-friendly plain text.
    /// Device-specific printing and PDF rendering remain in the WinForms layer.
    /// </summary>
    public sealed class SalePrintService : ISalePrintService
    {
        public Task<string> GenerateSalePrintAsync(Sale sale, SaleReceiptSettlement? settlement = null)
        {
            ArgumentNullException.ThrowIfNull(sale);

            var details = sale.SaleDetails ?? new List<SaleDetail>();
            var culture = CultureInfo.CurrentCulture;
            var receipt = new StringBuilder();
            var invoice = string.IsNullOrWhiteSpace(sale.InvoiceNo)
                ? $"Sale #{sale.Id}"
                : sale.InvoiceNo.Trim();
            var customer = !string.IsNullOrWhiteSpace(sale.CustomerName)
                ? sale.CustomerName.Trim()
                : sale.CustomerId.HasValue
                    ? $"Customer #{sale.CustomerId.Value}"
                    : "Walk-in";

            receipt.AppendLine("SALE RECEIPT");
            receipt.AppendLine($"Invoice: {invoice}");
            receipt.AppendLine($"Date: {sale.SaleDate.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}");
            receipt.AppendLine($"Customer: {customer}");
            if (!string.IsNullOrWhiteSpace(sale.Status))
            {
                receipt.AppendLine($"Status: {sale.Status.Trim()}");
            }

            receipt.AppendLine(new string('-', 48));
            foreach (var detail in details)
            {
                var productName = !string.IsNullOrWhiteSpace(detail.Product?.Name)
                    ? detail.Product.Name.Trim()
                    : $"Product #{detail.ProductId}";
                var lineTotal = detail.LineTotal != 0m
                    ? detail.LineTotal
                    : detail.CalculateLineTotal();

                receipt.AppendLine(productName);
                receipt.AppendLine($"  Quantity: {detail.Quantity} × {FormatAmount(detail.UnitPrice, culture)}");
                receipt.AppendLine($"  Discount: {FormatAmount(detail.DiscountAmount, culture)}");
                receipt.AppendLine($"  Tax: {FormatAmount(detail.TaxAmount, culture)}");
                receipt.AppendLine($"  Line total: {FormatAmount(lineTotal, culture)}");
            }

            var subtotal = details.Sum(detail => detail.Quantity * detail.UnitPrice);
            var discountTotal = details.Sum(detail => detail.DiscountAmount);
            var taxTotal = details.Sum(detail => detail.TaxAmount);

            receipt.AppendLine(new string('-', 48));
            receipt.AppendLine($"Subtotal: {FormatAmount(subtotal, culture)}");
            receipt.AppendLine($"Discount: -{FormatAmount(discountTotal, culture)}");
            receipt.AppendLine($"Tax: {FormatAmount(taxTotal, culture)}");
            // The persisted sale header is the financial source of truth; do not
            // silently replace the charged total with a recalculation at print time.
            receipt.AppendLine($"Total: {FormatAmount(sale.TotalAmount, culture)}");

            if (settlement is not null)
            {
                receipt.AppendLine($"Paid: {FormatAmount(settlement.AmountPaid, culture)}");
                if (settlement.AmountPaid > 0m && !string.IsNullOrWhiteSpace(settlement.PaymentMethod))
                {
                    receipt.AppendLine($"Payment method: {settlement.PaymentMethod.Trim()}");
                }
                if (settlement.AmountTendered > 0m
                    && string.Equals(settlement.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase))
                {
                    receipt.AppendLine($"Cash received: {FormatAmount(settlement.AmountTendered, culture)}");
                }
                if (settlement.ChangeDue > 0m)
                {
                    receipt.AppendLine($"Change due: {FormatAmount(settlement.ChangeDue, culture)}");
                }
                receipt.AppendLine($"Balance due: {FormatAmount(settlement.BalanceDue, culture)}");
            }

            return Task.FromResult(receipt.ToString());
        }

        private static string FormatAmount(decimal amount, CultureInfo culture)
        {
            return amount.ToString("N2", culture);
        }
    }
}
