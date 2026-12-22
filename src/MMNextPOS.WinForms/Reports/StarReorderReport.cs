using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Services;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// StarReorder Report – displays reorder level information for products.
    /// </summary>
    public class StarReorderReport : VoucherReportBase
    {
        private readonly ITranslationService _translationService;

        public StarReorderReport(IProductService productService, IInventoryService inventoryService, ISupplierService supplierService, ITranslationService translationService, IStarReorderReportRepository reorderRepo)
            : base(new VoucherTemplate(
            "Reorder Level Report",
            new[]
            {
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("Current Stock", 1.0f, ReportTextAlign.Center),
                new TableColumn("Reorder Level", 1.0f, ReportTextAlign.Center),
                new TableColumn("Reorder Qty", 1.0f, ReportTextAlign.Center),
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Days of Stock", 1.0f, ReportTextAlign.Center)
            },
            VoucherPaper.A4))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
            _translationService = translationService ?? throw new ArgumentNullException(nameof(translationService));
            _reorderRepo = reorderRepo ?? throw new ArgumentNullException(nameof(reorderRepo));
        }

        public async Task<byte[]> GenerateReorderReportAsync(int locationId, DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            AddMetaLine($"Location: {locationId}  As of: {asOfDate:yyyy-MM-dd}");

            // Get reorder reports for the location and date
            var reports = await _reorderRepo!.GetAllAsync(cancellationToken);
            var filteredReports = reports
                .Where(r => r.LocationId == locationId)
                .ToList();

            // If no reports found, we still need to show a message or empty table
            decimal totalProducts = 0;
            int totalReorderNeeded = 0;

            foreach (var report in filteredReports.OrderBy(r => r.ProductName))
            {
                // Create a detail row for each product
                AddRow(
                    report.ProductName,
                    report.CurrentStock.ToString(),
                    report.ReorderLevel.ToString(),
                    report.ReorderQuantity.ToString(),
                    report.SupplierName,
                    report.DaysOfStock.ToString()
                );

                if (report.CurrentStock < report.ReorderLevel)
                {
                    totalReorderNeeded++;
                }
                totalProducts++;
            }

            // Update footer labels
            AddTotalsLine($"Total Products: {totalProducts}");

            AddTotalsLine($"Products Needing Reorder: {totalReorderNeeded}");

            return CreateDocument().ToPdfBytes();
        }
    }
}
