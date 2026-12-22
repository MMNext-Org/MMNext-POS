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
    /// Advanced Net Sales Report - net sales with payment breakdown.
    /// </summary>
    public class NetSalesAdvancedReport : TableReportBase
    {
        public NetSalesAdvancedReport(ISalesService salesService)
            : base(new TableTemplate(
            "Advanced Net Sales Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Invoice #", 1f, ReportTextAlign.Center),
                new TableColumn("Net Amount", 1.2f, ReportTextAlign.Right),
                new TableColumn("Paid", 1f, ReportTextAlign.Right),
                new TableColumn("Method", 1f, ReportTextAlign.Center),
                new TableColumn("Status", 1f, ReportTextAlign.Center)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var sales = allSales.OrderBy(s => s.SaleDate).ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandNet = 0m;
            decimal grandCash = 0m;
            decimal grandCard = 0m;
            decimal grandCredit = 0m;

            foreach (var sale in sales)
            {
                var method = sale.PaymentMethod ?? "Cash";
                var isCash = string.Equals(method, "Cash", StringComparison.OrdinalIgnoreCase);
                var isCard = string.Equals(method, "Card", StringComparison.OrdinalIgnoreCase);



                AddRow(sale.SaleDate.ToString("yyyy-MM-dd"), sale.InvoiceNo ?? $"Sale #{sale.Id}", FormatCurrency(sale.NetAmount), FormatCurrency(sale.PaidAmount), method, sale.Status ?? "Draft");

                grandNet += sale.NetAmount;

                if (isCash)
                    grandCash += sale.PaidAmount;
                else if (isCard)
                    grandCard += sale.PaidAmount;
                else
                    grandCredit += sale.PaidAmount;
            }

            AddSummaryLine($"Total Net: {FormatCurrency(grandNet)}");
            AddSummaryLine($"Total Cash: {FormatCurrency(grandCash)}");
            AddSummaryLine($"Total Card: {FormatCurrency(grandCard)}");
            AddSummaryLine($"Total Credit: {FormatCurrency(grandCredit)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
