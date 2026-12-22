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
    /// Live Sale Voucher A4 Report (rptLiveSaleVoucherA4, T3) - A4 live sale voucher document.
    /// </summary>
    public class LiveSaleVoucherA4Report : VoucherReportBase
    {
        public LiveSaleVoucherA4Report(ISaleTempService saleTempService, IProductService productService, ICustomerService customerService)
            : base(new VoucherTemplate(
            "Live Sale Voucher (A4)",
            new[]
            {
                new TableColumn("Date", 1.0f, ReportTextAlign.Center),
                new TableColumn("Live Sale #", 1.0f, ReportTextAlign.Center),
                new TableColumn("Customer", 2.2f, ReportTextAlign.Left),
                new TableColumn("Status", 1.0f, ReportTextAlign.Center),
                new TableColumn("Amount", 1.2f, ReportTextAlign.Right)
            },
            VoucherPaper.A4,
            ShowSignatures: true))
        {
            _saleTempService = saleTempService ?? throw new ArgumentNullException(nameof(saleTempService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allTemps = await _saleTempService!.GetAllAsync(cancellationToken);
            var temps = allTemps
                .Where(t => t.SaleDate >= dateFrom && t.SaleDate < dateTo.AddDays(1))
                .OrderBy(t => t.SaleDate)
                .ToList();

            AddMetaLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalItems = 0;
            decimal grandAmount = 0m;

            foreach (var temp in temps)
            {
                var customer = temp.CustomerId.HasValue && temp.CustomerId.Value > 0
                    ? await _customerService!.GetByIdAsync(temp.CustomerId.Value, cancellationToken)
                    : null;

                AddRow(temp.SaleDate.ToString("yyyy-MM-dd"), $"LIVE-{temp.Id:D6}", customer?.Name ?? "Walk-in", temp.Status ?? "Draft", FormatCurrency(temp.TotalAmount));

                totalItems++;
                grandAmount += temp.TotalAmount;
            }

            AddTotalsLine($"Total Vouchers: {totalItems}");
            AddTotalsLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToPdfBytes();
        }
    }
}
