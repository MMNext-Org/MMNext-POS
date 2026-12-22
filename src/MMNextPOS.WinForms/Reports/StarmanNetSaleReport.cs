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
    /// Starman Net Sale Report (rptStarNetSaleReport, T3) - multi-site net sales summary.
    /// </summary>
    public class StarmanNetSaleReport : TableReportBase
    {
        public StarmanNetSaleReport(ISalesService salesService, ILocationService locationService)
            : base(new TableTemplate(
            "Starman Net Sale Report",
            new[]
            {
                new TableColumn("Location", 1f, ReportTextAlign.Left),
                new TableColumn("Sales Count", 0.9f, ReportTextAlign.Center),
                new TableColumn("Subtotal", 1.2f, ReportTextAlign.Right),
                new TableColumn("Discount", 0.9f, ReportTextAlign.Right),
                new TableColumn("Tax", 1f, ReportTextAlign.Right),
                new TableColumn("Net", 1f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var locations = await _locationService!.GetAllAsync(cancellationToken);
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);

            var byLocation = allSales
                .GroupBy(s => s.LocationId)
                .OrderBy(g => g.Key)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandSubtotal = 0m;
            decimal grandDiscount = 0m;
            decimal grandTax = 0m;
            decimal grandNet = 0m;

            foreach (var group in byLocation)
            {
                var locationSales = group.ToList();
                var location = group.Key.HasValue
                    ? await _locationService!.GetByIdAsync(group.Key.Value, cancellationToken)
                    : null;

                var subtotal = locationSales.Sum(s => s.SubTotal);
                var discount = locationSales.Sum(s => s.DiscountAmount);
                var tax = locationSales.Sum(s => s.TaxAmount);
                var net = locationSales.Sum(s => s.NetAmount);



                AddRow(location?.Name ?? "All Locations", locationSales.Count.ToString(), FormatCurrency(subtotal), FormatCurrency(discount), FormatCurrency(tax), FormatCurrency(net));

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
