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
    /// Warehouse Adjust Voucher Slip Report (rpWarehouseAdjustVoucherSlip, T3) - warehouse adjustment slip.
    /// </summary>
    public class WarehouseAdjustVoucherSlipReport : VoucherReportBase
    {
        public WarehouseAdjustVoucherSlipReport(IProductService productService, IInventoryService inventoryService, ILocationService locationService)
            : base(new VoucherTemplate(
            "Warehouse Adjust Voucher Slip",
            new[]
            {
                new TableColumn("Date", 1.0f, ReportTextAlign.Center),
                new TableColumn("Movement #", 1.0f, ReportTextAlign.Center),
                new TableColumn("Location", 2.2f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("Reason", 2.2f, ReportTextAlign.Left),
                new TableColumn("Qty Adj", 0.7f, ReportTextAlign.Center)
            },
            VoucherPaper.A4,
            ShowSignatures: true))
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

            AddMetaLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalLines = 0;

            foreach (var movement in filtered)
            {
                var location = movement.LocationId.HasValue
                    ? await _locationService!.GetByIdAsync(movement.LocationId.Value, cancellationToken)
                    : null;

                var details = await _inventoryService!.GetStockMovementDetailsAsync(movement.Id, cancellationToken);

                foreach (var d in details)
                {
                    var product = await _productService!.GetByIdAsync(d.ProductId, cancellationToken);

                    AddRow(movement.MovementDate.ToString("yyyy-MM-dd"), movement.MovementNo, location?.Name ?? "-", product?.Name ?? $"Product {d.ProductId}", movement.Reason ?? "-", d.Quantity.ToString());

                    totalLines++;
                }
            }

            AddTotalsLine($"Total Lines: {totalLines}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToPdfBytes();
        }
    }
}
