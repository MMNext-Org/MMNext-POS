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
    /// Stock Movement Journal Report - lists all stock movements with filtering.
    /// </summary>
    public class StockMovementReport : TableReportBase
    {
        private List<StockMovement> _movements = new();

        public StockMovementReport(IInventoryService inventoryService, ILocationService locationService, IProductService productService)
            : base(new TableTemplate(
            "Stock Movement Journal",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Left),
                new TableColumn("Type", 1f, ReportTextAlign.Left),
                new TableColumn("Ref #", 1f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("Location", 1f, ReportTextAlign.Left),
                new TableColumn("Qty In", 0.9f, ReportTextAlign.Right),
                new TableColumn("Qty Out", 0.9f, ReportTextAlign.Right),
                new TableColumn("Balance", 1.2f, ReportTextAlign.Right),
                new TableColumn("Reason", 1f, ReportTextAlign.Left)
            }, Landscape: true))
        {
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
        }

        /// <summary>
        /// Populates the report with stock movement data.
        /// </summary>
        public async Task PopulateAsync(
            DateTime fromDate,
            DateTime toDate,
            string? movementType = null,
            int? productId = null,
            int? locationId = null,
            CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            // Note: IInventoryService.GetStockMovementsAsync returns all movements;
            // we filter in memory below.
            _movements = (await _inventoryService!.GetStockMovementsAsync(locationId, movementType, cancellationToken) ?? new List<StockMovement>()).ToList()!;

            // Apply filters
            _movements = _movements.Where(m => m.MovementDate >= fromDate && m.MovementDate <= toDate).ToList();

            if (!string.IsNullOrEmpty(movementType))
                _movements = _movements.Where(m => m.MovementType.Equals(movementType, StringComparison.OrdinalIgnoreCase)).ToList();

            if (productId.HasValue)
                _movements = _movements.Where(m => m.ProductId == productId.Value).ToList();

            if (locationId.HasValue)
                _movements = _movements.Where(m => m.LocationId == locationId.Value).ToList();

            // Update header
            AddParameterLine($"Period: {FormatDate(fromDate)} to {FormatDate(toDate)}");
            var filters = new List<string>();
            if (!string.IsNullOrEmpty(movementType)) filters.Add($"Type: {movementType}");
            if (productId.HasValue) filters.Add($"Product ID: {productId.Value}");
            if (locationId.HasValue) filters.Add($"Location ID: {locationId.Value}");
            AddParameterLine($"Filter: {(filters.Any() ? string.Join(", ", filters) : "All Movements")}");

            // Populate detail rows
            int totalIn = 0;
            int totalOut = 0;
            foreach (var movement in _movements.OrderBy(m => m.MovementDate))
            {
                var product = movement.ProductId.HasValue ? await _productService!.GetByIdAsync(movement.ProductId.Value, cancellationToken) : null;
                var location = movement.LocationId.HasValue ? await _locationService!.GetByIdAsync(movement.LocationId.Value, cancellationToken) : null;

                bool isIn = movement.MovementType.Equals("Receive", StringComparison.OrdinalIgnoreCase) ||
                           movement.MovementType.Equals("Purchase", StringComparison.OrdinalIgnoreCase) ||
                           movement.MovementType.Equals("Transfer In", StringComparison.OrdinalIgnoreCase) ||
                           movement.MovementType.Equals("Return", StringComparison.OrdinalIgnoreCase) ||
                           movement.MovementType.Equals("Adjustment", StringComparison.OrdinalIgnoreCase);

                int qtyIn = isIn ? movement.Quantity : 0;
                int qtyOut = !isIn ? movement.Quantity : 0;

                totalIn += qtyIn;
                totalOut += qtyOut;

                AddRow(FormatDateTime(movement.MovementDate), movement.MovementType, movement.Id.ToString(), product?.Name ?? $"Product #{movement.ProductId ?? 0}", location?.Name ?? "N/A", qtyIn > 0 ? qtyIn.ToString() : "", qtyOut > 0 ? qtyOut.ToString() : "", "N/A", movement.Reason ?? "");
            }

            // Update footer
            AddSummaryLine($"Total In: {totalIn:N0}");
            AddSummaryLine($"Total Out: {totalOut:N0}");
            var net = totalIn - totalOut;
            AddSummaryLine($"Net Movement: {net:+#;-#;0}");
        }

        public async Task<byte[]> GenerateStockMovementAsync(
            DateTime fromDate,
            DateTime toDate,
            string? movementType = null,
            int? productId = null,
            int? locationId = null,
            CancellationToken cancellationToken = default)
        {
            await PopulateAsync(fromDate, toDate, movementType, productId, locationId, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
