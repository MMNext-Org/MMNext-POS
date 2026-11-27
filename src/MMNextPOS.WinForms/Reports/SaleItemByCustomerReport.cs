using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using DevExpress.Drawing.Printing;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// Sale Item By Customer Report - item sales grouped by customer.
    /// </summary>
    public class SaleItemByCustomerReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _totalCustomersLabel;
        private XRLabel? _totalAmountLabel;

        public SaleItemByCustomerReport(ISalesService salesService, ICustomerService customerService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptSaleItemByCustomer";
            DisplayName = "Sale Item By Customer Report";
            PageWidth = 827;
            PageHeight = 1169;
            Margins = new Margins(50, 50, 50, 50);
            PaperKind = DXPaperKind.A4;
            Font = new Font("Segoe UI", 9);

            var headerBand = new ReportHeaderBand { HeightF = 120 };
            var detailBand = new DetailBand { HeightF = 25 };
            var footerBand = new ReportFooterBand { HeightF = 80 };

            Bands.Add(headerBand);
            Bands.Add(detailBand);
            Bands.Add(footerBand);

            BuildHeader(headerBand);
            BuildDetail(detailBand);
            BuildFooter(footerBand);
        }

        private void BuildHeader(ReportHeaderBand band)
        {
            float yPos = 5;

            var companyHeader = CreateCompanyHeader(yPos, 727);
            band.Controls.Add(companyHeader);
            yPos += 85;

            var titleLabel = CreateReportTitle("Sale Item By Customer Report", yPos, 727);
            band.Controls.Add(titleLabel);
            yPos += 35;

            _reportDateLabel = new XRLabel
            {
                Text = "Date Range: ",
                Font = new Font("Segoe UI", 10),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_reportDateLabel);
            yPos += 25;

            var sep = new XRLine
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 5;

            var headerTable = new XRTable
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 25)
            };
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Customer", "Product", "SKU", "Qty Sold", "Sales Amount" }));
            band.Controls.Add(headerTable);
        }

        private void BuildDetail(DetailBand band)
        {
            _detailTable = new XRTable
            {
                LocationF = new PointF(0, 0),
                SizeF = new SizeF(727, 25),
                Font = new Font("Segoe UI", 9)
            };
            _detailTable.Rows.Add(CreateDetailRow(new[] { "", "", "", "", "" }));
            band.Controls.Add(_detailTable);
        }

        private void BuildFooter(ReportFooterBand band)
        {
            float yPos = 5;

            var sep = new XRLine
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 10;

            _totalCustomersLabel = new XRLabel
            {
                Text = "Total Customers: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalCustomersLabel);

            _totalAmountLabel = new XRLabel
            {
                Text = "Total Amount: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(220, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalAmountLabel);
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);

            var customerItemSales = new Dictionary<(int CustomerId, int ProductId), (string CustomerName, string ProductName, string Sku, int Qty, decimal Amount)>();

            foreach (var sale in allSales)
            {
                var customer = await _customerService!.GetByIdAsync(sale.CustomerId, cancellationToken);
                var details = await _salesService!.GetSaleDetailsAsync(sale.Id, cancellationToken);
                foreach (var detail in details)
                {
                    var key = (sale.CustomerId, detail.ProductId);
                    if (!customerItemSales.TryGetValue(key, out var existing))
                    {
                        var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                        existing = (customer?.Name ?? $"Customer #{sale.CustomerId}", product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", 0, 0);
                    }
                    customerItemSales[key] = (
                        existing.CustomerName,
                        existing.ProductName,
                        existing.Sku,
                        existing.Qty + detail.Quantity,
                        existing.Amount + detail.LineTotal
                    );
                }
            }

            var ranked = customerItemSales
                .Select(kv => new { kv.Key.CustomerId, kv.Key.ProductId, kv.Value.CustomerName, kv.Value.ProductName, kv.Value.Sku, kv.Value.Qty, kv.Value.Amount })
                .OrderByDescending(x => x.Amount)
                .ToList();

            if (_reportDateLabel != null)
                _reportDateLabel.Text = $"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}";

            if (_detailTable != null)
            {
                while (_detailTable.Rows.Count > 1)
                {
                    _detailTable.Rows.RemoveAt(_detailTable.Rows.Count - 1);
                }
            }

            int totalCustomers = 0;
            decimal grandAmount = 0m;

            foreach (var item in ranked)
            {
                var row = new XRTableRow { HeightF = 25 };
                var cell0 = new XRTableCell { Text = item.CustomerName, TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                var cell1 = new XRTableCell { Text = item.ProductName, TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                var cell2 = new XRTableCell { Text = item.Sku, TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell3 = new XRTableCell { Text = item.Qty.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell4 = new XRTableCell { Text = FormatCurrency(item.Amount), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };

                row.Cells.Add(cell0);
                row.Cells.Add(cell1);
                row.Cells.Add(cell2);
                row.Cells.Add(cell3);
                row.Cells.Add(cell4);

                _detailTable?.Rows.Add(row);

                grandAmount += item.Amount;
            }

            totalCustomers = ranked.Select(x => x.CustomerId).Distinct().Count();

            if (_totalCustomersLabel != null)
                _totalCustomersLabel.Text = $"Total Customers: {totalCustomers}";
            if (_totalAmountLabel != null)
                _totalAmountLabel.Text = $"Total Amount: {FormatCurrency(grandAmount)}";
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            using var stream = new MemoryStream();
            this.ExportToPdf(stream);
            return stream.ToArray();
        }
    }
}
