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
    /// Top Supplier Table View Report - suppliers ranked by purchase volume in table format.
    /// </summary>
    public class TopSupplierTableViewReport : TableReportBase
    {
        public TopSupplierTableViewReport(IPurchaseService purchaseService, ISupplierService supplierService)
            : base(new TableTemplate(
            "Top Supplier Table View",
            new[]
            {
                new TableColumn("Rank", 1f, ReportTextAlign.Center),
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Purchases", 1f, ReportTextAlign.Center),
                new TableColumn("Total Amount", 1.2f, ReportTextAlign.Right)
            }))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, int topCount = 10, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);
            var supplierTotals = allPurchases
                .Where(p => p.PurchaseDate >= dateFrom && p.PurchaseDate < dateTo.AddDays(1))
                .GroupBy(p => p.SupplierId)
                .Select(g => new
                {
                    SupplierId = g.Key,
                    PurchaseCount = g.Count(),
                    TotalAmount = g.Sum(p => p.TotalAmount)
                })
                .OrderByDescending(x => x.TotalAmount)
                .Take(topCount)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandAmount = 0m;

            int rank = 0;
            foreach (var item in supplierTotals)
            {
                rank++;
                var supplier = await _supplierService!.GetByIdAsync(item.SupplierId, cancellationToken);



                AddRow(rank.ToString(), supplier?.Name ?? $"Supplier #{item.SupplierId}", item.PurchaseCount.ToString(), FormatCurrency(item.TotalAmount));

                grandAmount += item.TotalAmount;
            }

            AddSummaryLine($"Total Suppliers: {rank}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, int topCount = 10, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, topCount, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
