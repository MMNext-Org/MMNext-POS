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
    /// Barcode 40x30 Extended Report (rptBarcode40x30X, T3) - extended-field 40×30 mm labels.
    /// </summary>
    public class Barcode40x30ExtendedReport : BaseReport
    {
        private XRTable? _labelsTable;
        private List<Product> _products = new();

        public Barcode40x30ExtendedReport(IProductService productService)
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptBarcode40x30X";
            DisplayName = "Barcode Label 40x30 mm (Extended)";
            PageWidth = 827;
            PageHeight = 1169;
            Margins = new Margins(25, 25, 25, 25);
            PaperKind = DXPaperKind.A4;
            Font = new Font("Segoe UI", 8);

            var headerBand = new ReportHeaderBand { HeightF = 60 };
            var detailBand = new DetailBand { HeightF = 85 };
            var pageFooterBand = new PageFooterBand { HeightF = 30 };

            Bands.Add(headerBand);
            Bands.Add(detailBand);
            Bands.Add(pageFooterBand);

            BuildHeader(headerBand);
            BuildDetail(detailBand);
            BuildPageFooter(pageFooterBand);
        }

        private void BuildHeader(ReportHeaderBand band)
        {
            band.Controls.Add(new XRLabel
            {
                Text = "Barcode Labels - 40x30 mm (Extended)",
                Font = new Font("Segoe UI", 12, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 122, 204),
                LocationF = new PointF(0, 10),
                SizeF = new SizeF(400, 22),
                TextAlignment = TextAlignment.MiddleLeft
            });
        }

        private void BuildDetail(DetailBand band)
        {
            _labelsTable = new XRTable
            {
                LocationF = new PointF(0, 0),
                SizeF = new SizeF(777, 80),
                Font = new Font("Segoe UI", 7)
            };

            var tableRow = new XRTableRow { HeightF = 80 };
            var cell = new XRTableCell
            {
                WidthF = 777,
                Borders = BorderSide.All,
                BorderColor = Color.LightGray,
                BorderWidth = 1,
                Padding = new PaddingInfo(8, 8, 8, 8),
                TextAlignment = TextAlignment.TopLeft
            };

            var labelPanel = new XRPanel
            {
                LocationF = new PointF(0, 0),
                SizeF = new SizeF(761, 64),
                Borders = BorderSide.None
            };

            labelPanel.Controls.Add(new XRLabel
            {
                Name = "lblName",
                Font = new Font("Segoe UI", 7, FontStyle.Bold),
                LocationF = new PointF(0, 0),
                SizeF = new SizeF(761, 16),
                TextAlignment = TextAlignment.MiddleCenter,
                WordWrap = true,
                Multiline = true
            });

            labelPanel.Controls.Add(new XRLabel
            {
                Name = "lblSku",
                Font = new Font("Segoe UI", 6),
                ForeColor = Color.Gray,
                LocationF = new PointF(0, 17),
                SizeF = new SizeF(761, 10),
                TextAlignment = TextAlignment.MiddleCenter
            });

            labelPanel.Controls.Add(new XRBarCode
            {
                Name = "barcode",
                Symbology = new DevExpress.XtraPrinting.BarCode.Code128Generator(),
                Module = 1.2f,
                LocationF = new PointF(5, 28),
                SizeF = new SizeF(751, 28),
                TextAlignment = TextAlignment.MiddleCenter,
                AutoModule = true,
                ShowText = true,
                Font = new Font("Consolas", 5)
            });

            labelPanel.Controls.Add(new XRLabel
            {
                Name = "lblPrice",
                Font = new Font("Segoe UI", 6, FontStyle.Bold),
                LocationF = new PointF(0, 58),
                SizeF = new SizeF(761, 10),
                TextAlignment = TextAlignment.MiddleCenter
            });

            cell.Controls.Add(labelPanel);
            tableRow.Cells.Add(cell);
            _labelsTable.Rows.Add(tableRow);

            band.Controls.Add(_labelsTable);
        }

        private void BuildPageFooter(PageFooterBand band)
        {
            band.Controls.Add(new XRLabel
            {
                Text = $"Printed: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                Font = new Font("Segoe UI", 6),
                ForeColor = Color.Gray,
                LocationF = new PointF(0, 5),
                SizeF = new SizeF(300, 15),
                TextAlignment = TextAlignment.MiddleLeft
            });
        }

        public async Task PopulateAsync(List<int>? productIds = null, bool activeOnly = true, CancellationToken cancellationToken = default)
        {
            _products = (await _productService!.GetAllAsync(cancellationToken)).ToList();

            if (activeOnly)
                _products = _products.Where(p => p.IsActive && !p.IsDeleted).ToList();

            if (productIds != null && productIds.Any())
                _products = _products.Where(p => productIds.Contains(p.Id)).ToList();
        }

        public async Task<byte[]> GenerateSummaryAsync(List<int>? productIds = null, bool activeOnly = true, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(productIds, activeOnly, cancellationToken);

            using var stream = new MemoryStream();
            this.ExportToPdf(stream);
            return stream.ToArray();
        }
    }
}
