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
    /// Warehouse Stock In/Out Report (rptWarehouseStockInOut, T3) - warehouse stock in and out summary.
    /// </summary>
    public class WarehouseStockInOutReport : TableReportBase
    {
        public WarehouseStockInOutReport(IProductService productService, IInventoryService inventoryService, ILocationService locationService)
            : base(new TableTemplate(
            "Warehouse Stock In/Out Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Warehouse", 1f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("Direction", 1f, ReportTextAlign.Center),
                new TableColumn("Qty", 0.9f, ReportTextAlign.Center),
                new TableColumn("Value", 1.2f, ReportTextAlign.Right)
            }))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var movements = await _inventoryService!.GetStockMovementsAsync(null, null, cancellationToken);
            var filtered = movements
                .Where(m => m.MovementDate >= dateFrom && m.MovementDate < dateTo.AddDays(1) &&
                            m.MovementTypeEnum.IsStockIncrease() || m.MovementTypeEnum.IsStockDecrease())
                .OrderBy(m => m.MovementDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalIn = 0;
            int totalOut = 0;

            foreach (var movement in filtered)
            {
                var location = movement.LocationId.HasValue
                    ? await _locationService!.GetByIdAsync(movement.LocationId.Value, cancellationToken)
                    : null;

                var details = await _inventoryService!.GetStockMovementDetailsAsync(movement.Id, cancellationToken);
                var isIncrease = movement.MovementTypeEnum.IsStockIncrease();

                foreach (var d in details)
                {
                    var product = await _productService!.GetByIdAsync(d.ProductId, cancellationToken);


                    AddRow(movement.MovementDate.ToString("yyyy-MM-dd"), location?.Name ?? "-", product?.Name ?? $"Product {d.ProductId}", isIncrease ? "IN" : "OUT", d.Quantity.ToString(), FormatCurrency(d.UnitCost * d.Quantity));

                    if (isIncrease) totalIn += d.Quantity;
                    else totalOut += d.Quantity;
                }
            }

            AddSummaryLine($"Total In: {totalIn}");
            AddSummaryLine($"Total Out: {totalOut}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
