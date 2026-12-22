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
    /// Warehouse Stock Adjust Report (rptWarehouseStockAdjust, T3) - warehouse adjustments summary.
    /// </summary>
    public class WarehouseStockAdjustReport : TableReportBase
    {
        public WarehouseStockAdjustReport(IProductService productService, IInventoryService inventoryService, ILocationService locationService)
            : base(new TableTemplate(
            "Warehouse Stock Adjust Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Warehouse", 1f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Reason", 1f, ReportTextAlign.Left),
                new TableColumn("Qty Adj", 0.9f, ReportTextAlign.Center)
            }))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var movements = await _inventoryService!.GetStockMovementsAsync(null, StockMovementType.Adjust.ToDbString(), cancellationToken);
            var filtered = movements
                .Where(m => m.MovementDate >= dateFrom && m.MovementDate < dateTo.AddDays(1))
                .OrderBy(m => m.MovementDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalAdjustments = 0;
            int grandQty = 0;

            foreach (var movement in filtered)
            {
                var location = movement.LocationId.HasValue
                    ? await _locationService!.GetByIdAsync(movement.LocationId.Value, cancellationToken)
                    : null;

                var details = await _inventoryService!.GetStockMovementDetailsAsync(movement.Id, cancellationToken);

                foreach (var d in details)
                {
                    var product = await _productService!.GetByIdAsync(d.ProductId, cancellationToken);


                    AddRow(movement.MovementDate.ToString("yyyy-MM-dd"), location?.Name ?? "-", product?.Name ?? $"Product {d.ProductId}", product?.Sku ?? $"P{d.ProductId}", movement.Reason ?? "-", d.Quantity.ToString());

                    totalAdjustments++;
                    grandQty += d.Quantity;
                }
            }

            AddSummaryLine($"Total Adjustments: {totalAdjustments}");
            AddSummaryLine($"Total Qty: {grandQty}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
