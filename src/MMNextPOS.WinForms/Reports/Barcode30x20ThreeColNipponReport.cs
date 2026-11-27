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
    /// Barcode 30x20 Three Column Nippon Report (rptBarcode30x20_3Col_Nippon, T3) - Nippon 3-column variant.
    /// </summary>
    public class Barcode30x20ThreeColNipponReport : BaseReport
    {
        private XRTable? _labelsTable;
        private List<Product> _products = new();

        public Barcode30x20ThreeColNipponReport(IProductService productService)
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptBarcode30x20_3Col_Nippon";
            DisplayName = "Barcode Label 30x20 mm (3 Column Nippon)";
            PageWidth = 827;
            PageHeight = 1169;
            Margins = new Margins(25, 25, 25, 25);
            PaperKind = DXPaperKind.A4;
            Font = new Font("Segoe UI", 8);

            var headerBand = new ReportHeaderBand { HeightF = 60 };
            var detailBand = new DetailBand { HeightF = 75 };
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
                Text = "Barcode Labels - 30x20 mm (3 Column Nippon)",
                Font = new Font("Segoe UI", 12, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 122, 204),
                LocationF = new PointF(0, 10),
                SizeF = new SizeF(450, 22),
                TextAlignment = TextAlignment.MiddleLeft
            });
        }

        private void BuildDetail(DetailBand band)
        {
            _labelsTable = new XRTable
            {
                LocationF = new PointF(0, 0),
                SizeF = new SizeF(777, 70),
                Font = new Font("Segoe UI", 7)
            };

            // Three columns per row (Nippon layout: barcode top, name bottom)
            var tableRow = new XRTableRow { HeightF = 70 };
            for (int col = 0; col < 3; col++)
            {
                var cell = new XRTableCell
                {
                    WidthF = 259,
                    Borders = BorderSide.All,
                    BorderColor = Color.LightGray,
                    BorderWidth = 1,
                    Padding = new PaddingInfo(6, 6, 6, 6),
                    TextAlignment = TextAlignment.TopLeft
                };

                var labelPanel = new XRPanel
                {
                    LocationF = new PointF(0, 0),
                    SizeF = new SizeF(247, 54),
                    Borders = BorderSide.None
                };

                labelPanel.Controls.Add(new XRBarCode
                {
                    Name = $"barcode_{col}",
                    Symbology = new DevExpress.XtraPrinting.BarCode.Code128Generator(),
                    Module = 1.1f,
                    LocationF = new PointF(5, 2),
                    SizeF = new SizeF(237, 34),
                    TextAlignment = TextAlignment.MiddleCenter,
                    AutoModule = true,
                    ShowText = true,
                    Font = new Font("Consolas", 5)
                });

                labelPanel.Controls.Add(new XRLabel
                {
                    Name = $"lblName_{col}",
                    Font = new Font("Segoe UI", 6),
                    ForeColor = Color.Gray,
                    LocationF = new PointF(0, 37),
                    SizeF = new SizeF(247, 11),
                    TextAlignment = TextAlignment.MiddleCenter,
                    WordWrap = true,
                    Multiline = true
                });

                labelPanel.Controls.Add(new XRLabel
                {
                    Name = $"lblSku_{col}",
                    Font = new Font("Segoe UI", 6, FontStyle.Bold),
                    LocationF = new PointF(0, 49),
                    SizeF = new SizeF(247, 11),
                    TextAlignment = TextAlignment.MiddleCenter
                });

                cell.Controls.Add(labelPanel);
                tableRow.Cells.Add(cell);
            }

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
