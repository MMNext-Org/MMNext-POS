using System;
using System.Collections.Generic;

namespace MMNextPOS.Application.Services
{
    public interface ICustomerDisplayService
    {
        IReadOnlyList<string> FormatSale(string? lastItemName, decimal lastItemAmount,
            decimal total, decimal tendered, decimal change, int width = 20);
    }

    /// <summary>
    /// Customer-facing pole display text (fixed-width lines): last item,
    /// running total, tendered and change — the transparency a standard POS
    /// shows the customer while the cashier rings up.
    /// </summary>
    public sealed class CustomerDisplayService : ICustomerDisplayService
    {
        public IReadOnlyList<string> FormatSale(string? lastItemName, decimal lastItemAmount,
            decimal total, decimal tendered, decimal change, int width = 20)
        {
            width = Math.Clamp(width, 16, 40);
            string Line(string label, decimal amount)
            {
                var amt = amount.ToString("N0");
                var text = label.Length + amt.Length + 1 > width
                    ? label[..Math.Max(0, width - amt.Length - 1)] + " " + amt
                    : label + new string(' ', width - label.Length - amt.Length) + amt;
                return text;
            }
            var lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(lastItemName)) lines.Add(Line(lastItemName.Trim(), lastItemAmount));
            lines.Add(Line("TOTAL", total));
            if (tendered > 0) lines.Add(Line("TENDERED", tendered));
            if (change > 0) lines.Add(Line("CHANGE", change));
            return lines;
        }
    }
}
