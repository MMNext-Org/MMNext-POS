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
    /// Sale Return Table View Report (rptSaleReturnReportTableView, T2) - returned sales in table format.
    /// </summary>
    public class SaleReturnTableViewReport : TableReportBase
    {
        private readonly ISalesReturnService _salesReturnService;

        public SaleReturnTableViewReport(ISalesReturnService salesReturnService, ICustomerService customerService)
            : base(new TableTemplate(
            "Sale Return Table View",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Return #", 1f, ReportTextAlign.Center),
                new TableColumn("Customer", 2.2f, ReportTextAlign.Left),
                new TableColumn("Amount", 1.2f, ReportTextAlign.Right),
                new TableColumn("Status", 1f, ReportTextAlign.Center)
            }))
        {
            _salesReturnService = salesReturnService ?? throw new ArgumentNullException(nameof(salesReturnService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allReturns = await _salesReturnService!.GetAllAsync(cancellationToken);
            var returns = allReturns
                .Where(r => r.ReturnDate >= dateFrom && r.ReturnDate < dateTo.AddDays(1))
                .OrderBy(r => r.ReturnDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalReturns = 0;
            decimal grandAmount = 0m;

            foreach (var ret in returns)
            {
                var customer = ret.CustomerId > 0
                    ? await _customerService!.GetByIdAsync(ret.CustomerId, cancellationToken)
                    : null;



                AddRow(ret.ReturnDate.ToString("yyyy-MM-dd"), ret.ReturnNo, customer?.Name ?? $"Customer #{ret.CustomerId}", FormatCurrency(ret.TotalAmount), ret.Status);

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
