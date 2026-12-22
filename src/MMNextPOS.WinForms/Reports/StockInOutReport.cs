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
    /// Stock In/Out Report - tracks stock movements over a date range.
    /// </summary>
    public class StockInOutReport : TableReportBase
    {
        public StockInOutReport(IProductService productService, IInventoryService inventoryService, ICustomerService customerService)
            : base(new TableTemplate(
            "Stock In/Out Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Movement Type", 1f, ReportTextAlign.Center),
                new TableColumn("Qty In", 0.9f, ReportTextAlign.Center),
                new TableColumn("Qty Out", 0.9f, ReportTextAlign.Center),
                new TableColumn("Balance", 1.2f, ReportTextAlign.Right)
            }))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allMovements = await _inventoryService!.GetStockMovementsAsync(null, null, cancellationToken);
            var movements = allMovements.Where(m => m.MovementDate >= dateFrom && m.MovementDate < dateTo.AddDays(1)).ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalIn = 0;
            int totalOut = 0;

            foreach (var movement in allMovements.OrderBy(m => m.MovementDate))
            {
                var movementDetails = await _inventoryService!.GetStockMovementDetailsAsync(movement.Id, cancellationToken);

                foreach (var detail in movementDetails)
                {
                    var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);

                    var movementType = movement.MovementType switch
                    {
                        "Purchase" or "Receive" => "In",
                        "Sale" or "Issue" or "Adjust" => "Out",
                        _ => "Other"
                    };
                    var qtyIn = movement.MovementType == "Purchase" || movement.MovementType == "Receive" ? detail.Quantity : 0;
                    var qtyOut = movement.MovementType == "Sale" || movement.MovementType == "Issue" ? detail.Quantity : 0;


                    AddRow(movement.MovementDate.ToString("yyyy-MM-dd"), product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", movementType, qtyIn.ToString(), qtyOut.ToString());

                    if (movement.MovementType == "Purchase" || movement.MovementType == "Receive")
                        totalIn += detail.Quantity;
                    else if (movement.MovementType == "Sale" || movement.MovementType == "Issue")
                        totalOut += detail.Quantity;
                }
            }

            AddSummaryLine($"Total In: {totalIn}");
            AddSummaryLine($"Total Out: {totalOut}");
            AddSummaryLine($"Net Balance: {totalIn - totalOut}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
