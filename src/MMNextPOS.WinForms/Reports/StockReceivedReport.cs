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
    /// Received Stock Report - stock receive movements.
    /// </summary>
    public class StockReceivedReport : TableReportBase
    {
        public StockReceivedReport(IProductService productService, IInventoryService inventoryService)
            : base(new TableTemplate(
            "Received Stock Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Movement #", 1f, ReportTextAlign.Center),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Qty Received", 0.9f, ReportTextAlign.Center)
            }))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allMovements = await _inventoryService!.GetStockMovementsAsync(null, StockMovementType.Receive.ToDbString(), cancellationToken);
            var movements = allMovements
                .Where(m => m.MovementDate >= dateFrom && m.MovementDate < dateTo.AddDays(1))
                .OrderBy(m => m.MovementDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalItems = 0;
            decimal grandValue = 0m;

            foreach (var movement in movements)
            {
                var details = await _inventoryService!.GetStockMovementDetailsAsync(movement.Id, cancellationToken);

                foreach (var detail in details)
                {
                    var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);



                    AddRow(movement.MovementDate.ToString("yyyy-MM-dd"), movement.MovementNo, product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", movement.SupplierId > 0 ? $"Supp {movement.SupplierId}" : "-", detail.Quantity.ToString());

                    totalItems++;
                    grandValue += detail.UnitCost * detail.Quantity;
                }
            }

            AddSummaryLine($"Total Items: {totalItems}");
            AddSummaryLine($"Total Value: {FormatCurrency(grandValue)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
