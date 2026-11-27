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
    /// Monthly Sale Profit Detail Report - monthly profit detail by product.
    /// </summary>
    public class MonthlySaleProfitDetailReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _totalProductsLabel;
        private XRLabel? _totalAmountLabel;

        public MonthlySaleProfitDetailReport(ISalesService salesService, IProductService productService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptMonthlySaleProfitDetail";
            DisplayName = "Monthly Sale Profit Detail Report";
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

            var titleLabel = CreateReportTitle("Monthly Sale Profit Detail Report", yPos, 727);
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
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Month", "Product", "SKU", "Qty Sold", "Sales Amount" }));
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

            _totalProductsLabel = new XRLabel
            {
                Text = "Total Products: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalProductsLabel);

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

            var productSales = new Dictionary<(int ProductId, string Month), (string Name, string Sku, int Qty, decimal Amount)>();

            foreach (var sale in allSales)
            {
                var month = new DateTime(sale.SaleDate.Year, sale.SaleDate.Month, 1);
                var details = await _salesService!.GetSaleDetailsAsync(sale.Id, cancellationToken);
                foreach (var detail in details)
                {
                    var key = (detail.ProductId, month.ToString("yyyy-MM"));
                    if (!productSales.TryGetValue(key, out var existing))
                    {
                        var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                        existing = (product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", 0, 0);
                    }
                    productSales[key] = (
                        existing.Name,
                        existing.Sku,
                        existing.Qty + detail.Quantity,
                        existing.Amount + detail.LineTotal
                    );
                }
            }

            var ranked = productSales
                .Select(kv => new { kv.Key.ProductId, kv.Key.Month, kv.Value.Name, kv.Value.Sku, kv.Value.Qty, kv.Value.Amount })
                .OrderBy(x => x.Month).ThenByDescending(x => x.Amount)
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

            int totalProducts = 0;
            decimal grandAmount = 0m;

            foreach (var item in ranked)
            {
                var row = new XRTableRow { HeightF = 25 };
                var cell0 = new XRTableCell { Text = item.Month, TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell1 = new XRTableCell { Text = item.Name, TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                var cell2 = new XRTableCell { Text = item.Sku, TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell3 = new XRTableCell { Text = item.Qty.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell4 = new XRTableCell { Text = FormatCurrency(item.Amount), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };

                row.Cells.Add(cell0);
                row.Cells.Add(cell1);
                row.Cells.Add(cell2);
                row.Cells.Add(cell3);
                row.Cells.Add(cell4);

                _detailTable?.Rows.Add(row);

                totalProducts++;
                grandAmount += item.Amount;
            }

            if (_totalProductsLabel != null)
                _totalProductsLabel.Text = $"Total Products: {totalProducts}";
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
