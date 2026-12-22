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
    /// Stock Adjustment Voucher Slip Report - slip format stock adjustment document.
    /// </summary>
    public class StockAdjustVoucherSlipReport : VoucherReportBase
    {
        public StockAdjustVoucherSlipReport(IProductService productService, IInventoryService inventoryService)
            : base(new VoucherTemplate(
            "Stock Adjustment Voucher Slip",
            new[]
            {
                new TableColumn("Date", 1.0f, ReportTextAlign.Center),
                new TableColumn("Movement #", 1.0f, ReportTextAlign.Center),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 1.0f, ReportTextAlign.Center),
                new TableColumn("Reason", 2.2f, ReportTextAlign.Left),
                new TableColumn("Qty Adj", 0.7f, ReportTextAlign.Center)
            },
            VoucherPaper.A4,
            ShowSignatures: true))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allMovements = await _inventoryService!.GetStockMovementsAsync(null, StockMovementType.Adjust.ToDbString(), cancellationToken);
            var movements = allMovements
                .Where(m => m.MovementDate >= dateFrom && m.MovementDate < dateTo.AddDays(1))
                .OrderBy(m => m.MovementDate)
                .ToList();

            AddMetaLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalAdjustments = 0;
            decimal grandValue = 0m;

            foreach (var movement in movements)
            {
                var details = await _inventoryService!.GetStockMovementDetailsAsync(movement.Id, cancellationToken);

                foreach (var detail in details)
                {
                    var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);

                    AddRow(movement.MovementDate.ToString("yyyy-MM-dd"), movement.MovementNo, product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", movement.Reason ?? "-", detail.Quantity.ToString());

                    totalAdjustments++;
                    grandValue += detail.UnitCost * detail.Quantity;
                }
            }

            AddTotalsLine($"Total Adjustments: {totalAdjustments}");
            AddTotalsLine($"Total Value: {FormatCurrency(grandValue)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToPdfBytes();
        }
    }
}
