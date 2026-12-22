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
    /// Warehouse Transfer Voucher Slip Report (rptWarehouseTransferVoucherSlip, T3) - remote warehouse transfer slip.
    /// </summary>
    public class WarehouseTransferVoucherSlipReport : VoucherReportBase
    {
        public WarehouseTransferVoucherSlipReport(IProductService productService, IStockTransferService transferService, ILocationService locationService)
            : base(new VoucherTemplate(
            "Warehouse Transfer Voucher Slip",
            new[]
            {
                new TableColumn("Date", 1.0f, ReportTextAlign.Center),
                new TableColumn("Transfer #", 1.0f, ReportTextAlign.Center),
                new TableColumn("From", 2.2f, ReportTextAlign.Left),
                new TableColumn("To", 2.2f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("Qty", 0.7f, ReportTextAlign.Center)
            },
            VoucherPaper.A4,
            ShowSignatures: true))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _transferService = transferService ?? throw new ArgumentNullException(nameof(transferService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allTransfers = await _transferService!.GetTransfersAsync(null, null, null, cancellationToken);
            var transfers = allTransfers
                .Where(t => t.TransferDate >= dateFrom && t.TransferDate < dateTo.AddDays(1))
                .OrderBy(t => t.TransferDate)
                .ToList();

            AddMetaLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalTransfers = 0;
            int grandQty = 0;

            foreach (var transfer in transfers)
            {
                var details = await _transferService!.GetTransferDetailsAsync(transfer.Id, cancellationToken);
                var fromLoc = await _locationService!.GetByIdAsync(transfer.FromLocationId, cancellationToken);
                var toLoc = await _locationService!.GetByIdAsync(transfer.ToLocationId, cancellationToken);

                foreach (var d in details)
                {
                    var product = await _productService!.GetByIdAsync(d.ProductId, cancellationToken);

                    AddRow(transfer.TransferDate.ToString("yyyy-MM-dd"), transfer.TransferNo, fromLoc?.Name ?? $"Loc {transfer.FromLocationId}", toLoc?.Name ?? $"Loc {transfer.ToLocationId}", product?.Name ?? $"Product {d.ProductId}", d.Quantity.ToString());

                    totalTransfers++;
                    grandQty += d.Quantity;
                }
            }

            AddTotalsLine($"Total Transfers: {totalTransfers}");
            AddTotalsLine($"Total Qty: {grandQty}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToPdfBytes();
        }
    }
}
