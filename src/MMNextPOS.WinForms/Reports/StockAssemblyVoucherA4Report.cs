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
    /// Stock Assembly Voucher A4 Report - A4 format assembly (BOM build) document.
    /// </summary>
    public class StockAssemblyVoucherA4Report : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _totalAssembliesLabel;
        private XRLabel? _totalValueLabel;

        private readonly IAssemblyService _assemblyService;

        public StockAssemblyVoucherA4Report(IProductService productService, IAssemblyService assemblyService)
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _assemblyService = assemblyService ?? throw new ArgumentNullException(nameof(assemblyService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptStockAssemblyVoucherA4";
            DisplayName = "Stock Assembly Voucher (A4)";
            PageWidth = 827;
            PageHeight = 1169;
            Margins = new Margins(50, 50, 50, 50);
            PaperKind = DXPaperKind.A4;
            Font = new Font("Segoe UI", 9);

            var headerBand = new ReportHeaderBand { HeightF = 140 };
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

            var titleLabel = CreateReportTitle("Stock Assembly Voucher (A4)", yPos, 727);
            band.Controls.Add(titleLabel);
            yPos += 35;

            _reportDateLabel = new XRLabel
            {
                Text = "Voucher Date: ",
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
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Date", "Assembly #", "Product", "SKU", "Qty Out", "Qty In" }));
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
            _detailTable.Rows.Add(CreateDetailRow(new[] { "", "", "", "", "", "" }));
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

            _totalAssembliesLabel = new XRLabel
            {
                Text = "Total Assemblies: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalAssembliesLabel);

            _totalValueLabel = new XRLabel
            {
                Text = "Total Value: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(220, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalValueLabel);
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            var allAssemblies = await _assemblyService!.GetAllAsync(cancellationToken);
            var assemblies = allAssemblies
                .Where(a => a.AssemblyDate >= dateFrom && a.AssemblyDate < dateTo.AddDays(1))
                .OrderBy(a => a.AssemblyDate)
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

            int totalAssemblies = 0;
            decimal grandValue = 0m;

            foreach (var assembly in assemblies)
            {
                var details = await _assemblyService!.GetAssemblyDetailsAsync(assembly.Id, cancellationToken);
                var outputProduct = await _productService!.GetByIdAsync(assembly.OutputProductId, cancellationToken);

                foreach (var detail in details)
                {
                    var component = await _productService!.GetByIdAsync(detail.ComponentProductId, cancellationToken);

                    var row = new XRTableRow { HeightF = 25 };
                    var cell0 = new XRTableCell { Text = assembly.AssemblyDate.ToString("yyyy-MM-dd"), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                    var cell1 = new XRTableCell { Text = assembly.AssemblyNo, TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                    var cell2 = new XRTableCell { Text = outputProduct?.Name ?? $"Product {assembly.OutputProductId}", TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                    var cell3 = new XRTableCell { Text = outputProduct?.Sku ?? $"P{assembly.OutputProductId}", TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                    var cell4 = new XRTableCell { Text = detail.Quantity.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                    var cell5 = new XRTableCell { Text = assembly.OutputQuantity.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };

                    row.Cells.Add(cell0);
                    row.Cells.Add(cell1);
                    row.Cells.Add(cell2);
                    row.Cells.Add(cell3);
                    row.Cells.Add(cell4);
                    row.Cells.Add(cell5);

                    _detailTable?.Rows.Add(row);

                    totalAssemblies++;
                    grandValue += detail.LineTotal;
                }
            }

            if (_totalAssembliesLabel != null)
                _totalAssembliesLabel.Text = $"Total Assemblies: {totalAssemblies}";
            if (_totalValueLabel != null)
                _totalValueLabel.Text = $"Total Value: {FormatCurrency(grandValue)}";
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
