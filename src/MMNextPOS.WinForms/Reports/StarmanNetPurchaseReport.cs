using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// Starman Net Purchase Report (rptStarNetPurchaseReport, T3) - multi-site net purchases.
    /// </summary>
    public class StarmanNetPurchaseReport : TableReportBase
    {
        public StarmanNetPurchaseReport(IPurchaseService purchaseService, ILocationService locationService)
            : base(new TableTemplate(
            "Starman Net Purchase Report",
            new[]
            {
                new TableColumn("Location", 1f, ReportTextAlign.Left),
                new TableColumn("Purchase Count", 0.9f, ReportTextAlign.Center),
                new TableColumn("Subtotal", 1.2f, ReportTextAlign.Right),
                new TableColumn("Discount", 0.9f, ReportTextAlign.Right),
                new TableColumn("Tax", 1f, ReportTextAlign.Right),
                new TableColumn("Net", 1f, ReportTextAlign.Right)
            }))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);
            var purchases = allPurchases
                .Where(p => p.PurchaseDate >= dateFrom && p.PurchaseDate < dateTo.AddDays(1))
                .ToList();

            var byLocation = purchases
                .GroupBy(p => p.LocationId)
                .OrderBy(g => g.Key)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandSubtotal = 0m;
            decimal grandDiscount = 0m;
            decimal grandTax = 0m;
            decimal grandNet = 0m;

            foreach (var group in byLocation)
            {
                var locationPurchases = group.ToList();
                var location = group.Key.HasValue
                    ? await _locationService!.GetByIdAsync(group.Key.Value, cancellationToken)
                    : null;

                var subtotal = locationPurchases.Sum(p => p.TotalAmount);
                var discount = locationPurchases.Sum(p => p.DiscountAmount);
                var tax = locationPurchases.Sum(p => p.TaxAmount);
                var net = locationPurchases.Sum(p => p.NetAmount);



                AddRow(location?.Name ?? "All Locations", locationPurchases.Count.ToString(), FormatCurrency(subtotal), FormatCurrency(discount), FormatCurrency(tax), FormatCurrency(net));

                grandSubtotal += subtotal;
                grandDiscount += discount;
                grandTax += tax;
                grandNet += net;
            }

            AddSummaryLine($"Total Subtotal: {FormatCurrency(grandSubtotal)}");
            AddSummaryLine($"Total Discount: {FormatCurrency(grandDiscount)}");
            AddSummaryLine($"Total Tax: {FormatCurrency(grandTax)}");
            AddSummaryLine($"Total Net: {FormatCurrency(grandNet)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
