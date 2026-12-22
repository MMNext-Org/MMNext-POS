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
    /// Stock Assembly Voucher A5 Report - A5 format assembly (BOM build) document.
    /// </summary>
    public class StockAssemblyVoucherA5Report : VoucherReportBase
    {
        public StockAssemblyVoucherA5Report(IProductService productService, IAssemblyService assemblyService)
            : base(new VoucherTemplate(
            "Stock Assembly Voucher (A5)",
            new[]
            {
                new TableColumn("Date", 1.0f, ReportTextAlign.Center),
                new TableColumn("Assembly #", 1.0f, ReportTextAlign.Center),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("Output Qty", 0.7f, ReportTextAlign.Center)
            },
            VoucherPaper.A5,
            ShowSignatures: true))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _assemblyService = assemblyService ?? throw new ArgumentNullException(nameof(assemblyService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allAssemblies = await _assemblyService!.GetAllAsync(cancellationToken);
            var assemblies = allAssemblies
                .Where(a => a.AssemblyDate >= dateFrom && a.AssemblyDate < dateTo.AddDays(1))
                .OrderBy(a => a.AssemblyDate)
                .ToList();

            AddMetaLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalAssemblies = 0;
            decimal grandValue = 0m;

            foreach (var assembly in assemblies)
            {
                var outputProduct = await _productService!.GetByIdAsync(assembly.OutputProductId, cancellationToken);

                AddRow(assembly.AssemblyDate.ToString("yyyy-MM-dd"), assembly.AssemblyNo, outputProduct?.Name ?? $"Product {assembly.OutputProductId}", assembly.OutputQuantity.ToString());

                totalAssemblies++;
                grandValue += assembly.TotalCost;
            }

            AddTotalsLine($"Total Assemblies: {totalAssemblies}");
            AddTotalsLine($"Total Value: {FormatCurrency(grandValue)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToPdfBytes();
        }
    }
}
