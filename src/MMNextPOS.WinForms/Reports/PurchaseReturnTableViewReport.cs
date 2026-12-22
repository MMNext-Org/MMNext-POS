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
    /// Purchase Return Table View Report (rptPurchaseReturnReportTableView, T2) - purchase returns in table format.
    /// </summary>
    public class PurchaseReturnTableViewReport : TableReportBase
    {
        private readonly IPurchaseReturnService _purchaseReturnService;

        public PurchaseReturnTableViewReport(IPurchaseReturnService purchaseReturnService, ISupplierService supplierService)
            : base(new TableTemplate(
            "Purchase Return Table View",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Return #", 1f, ReportTextAlign.Center),
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Amount", 1.2f, ReportTextAlign.Right),
                new TableColumn("Status", 1f, ReportTextAlign.Center)
            }))
        {
            _purchaseReturnService = purchaseReturnService ?? throw new ArgumentNullException(nameof(purchaseReturnService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allReturns = await _purchaseReturnService!.GetAllAsync(cancellationToken);
            var returns = allReturns
                .Where(r => r.ReturnDate >= dateFrom && r.ReturnDate < dateTo.AddDays(1))
                .OrderBy(r => r.ReturnDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalReturns = 0;
            decimal grandAmount = 0m;

            foreach (var ret in returns)
            {
                var supplier = ret.SupplierId > 0
                    ? await _supplierService!.GetByIdAsync(ret.SupplierId, cancellationToken)
                    : null;



                AddRow(ret.ReturnDate.ToString("yyyy-MM-dd"), ret.ReturnNo, supplier?.Name ?? $"Supplier #{ret.SupplierId}", FormatCurrency(ret.TotalAmount), ret.Status);

                totalReturns++;
                grandAmount += ret.TotalAmount;
            }

            AddSummaryLine($"Total Returns: {totalReturns}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
