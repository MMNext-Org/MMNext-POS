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
    /// Product Category By Supplier Report - product categories grouped by supplier.
    /// </summary>
    public class ProductCategoryBySupplierReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _totalSuppliersLabel;
        private XRLabel? _totalCategoriesLabel;

        public ProductCategoryBySupplierReport(IPurchaseService purchaseService, ISupplierService supplierService)
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptProductCategroyBySupplier";
            DisplayName = "Product Category By Supplier Report";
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

            var titleLabel = CreateReportTitle("Product Category By Supplier Report", yPos, 727);
            band.Controls.Add(titleLabel);
            yPos += 35;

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
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Supplier", "Category", "Product Count", "Total Purchased" }));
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
            _detailTable.Rows.Add(CreateDetailRow(new[] { "", "", "", "" }));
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

            _totalSuppliersLabel = new XRLabel
            {
                Text = "Total Suppliers: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalSuppliersLabel);

            _totalCategoriesLabel = new XRLabel
            {
                Text = "Total Categories: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(220, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalCategoriesLabel);
        }

        public async Task PopulateAsync(CancellationToken cancellationToken = default)
        {
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);

            // Aggregate purchases by supplier/product category using product SKU prefix as category proxy
            var supplierCategories = new Dictionary<int, Dictionary<string, int>>();

            foreach (var purchase in allPurchases)
            {
                var details = await _purchaseService!.GetPurchaseDetailsAsync(purchase.Id, cancellationToken);
                foreach (var detail in details)
                {
                    if (!supplierCategories.TryGetValue(purchase.SupplierId, out var categories))
                    {
                        categories = new Dictionary<string, int>();
                        supplierCategories[purchase.SupplierId] = categories;
                    }

                    var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                    var category = string.IsNullOrEmpty(product?.Sku) ? "General" : product.Sku.Substring(0, Math.Min(3, product.Sku.Length));

                    if (!categories.ContainsKey(category))
                        categories[category] = 0;
                    categories[category] += detail.Quantity;
                }
            }

            if (_detailTable != null)
            {
                while (_detailTable.Rows.Count > 1)
                {
                    _detailTable.Rows.RemoveAt(_detailTable.Rows.Count - 1);
                }
            }

            int totalSuppliers = 0;
            int totalCategories = 0;

            foreach (var kvp in supplierCategories.OrderBy(k => k.Key))
            {
                totalSuppliers++;
                var supplier = await _supplierService!.GetByIdAsync(kvp.Key, cancellationToken);

                foreach (var catKvp in kvp.Value.OrderByDescending(c => c.Value))
                {
                    totalCategories++;

                    var row = new XRTableRow { HeightF = 25 };
                    var cell0 = new XRTableCell { Text = supplier?.Name ?? $"Supplier #{kvp.Key}", TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                    var cell1 = new XRTableCell { Text = catKvp.Key, TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                    var cell2 = new XRTableCell { Text = catKvp.Value.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                    var cell3 = new XRTableCell { Text = catKvp.Value.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };

                    row.Cells.Add(cell0);
                    row.Cells.Add(cell1);
                    row.Cells.Add(cell2);
                    row.Cells.Add(cell3);

                    _detailTable?.Rows.Add(row);
                }
            }

            if (_totalSuppliersLabel != null)
                _totalSuppliersLabel.Text = $"Total Suppliers: {totalSuppliers}";
            if (_totalCategoriesLabel != null)
                _totalCategoriesLabel.Text = $"Total Categories: {totalCategories}";
        }

        public async Task<byte[]> GenerateSummaryAsync(CancellationToken cancellationToken = default)
        {
            await PopulateAsync(cancellationToken);

            using var stream = new MemoryStream();
            this.ExportToPdf(stream);
            return stream.ToArray();
        }
    }
}
