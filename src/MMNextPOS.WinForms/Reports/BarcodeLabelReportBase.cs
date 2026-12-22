using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// Base class for barcode-label reports on the template engine
    /// (see REPORTS-MIGRATION.md). Replaces the XtraReport
    /// versions: data loading stays here, layout is a
    /// <see cref="LabelTemplate"/> value supplied by each concrete report,
    /// and printing/preview goes through <see cref="ReportPrintHost"/>.
    /// Unlike the XtraReport versions, populated products are actually drawn
    /// on the labels.
    /// </summary>
    public abstract class BarcodeLabelReportBase
    {
        private readonly IProductService _productService;
        private List<Product> _products = new();

        protected BarcodeLabelReportBase(IProductService productService, LabelTemplate template)
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            Template = template ?? throw new ArgumentNullException(nameof(template));
        }

        public LabelTemplate Template { get; }

        public string DisplayName => Template.Title;

        /// <summary>Products loaded by the last PopulateAsync call.</summary>
        public IReadOnlyList<Product> Products => _products;

        public async Task PopulateAsync(
            List<int>? productIds = null,
            bool activeOnly = true,
            CancellationToken cancellationToken = default)
        {
            _products = (await _productService.GetAllAsync(cancellationToken)).ToList();

            if (activeOnly)
            {
                _products = _products.Where(p => p.IsActive && !p.IsDeleted).ToList();
            }

            if (productIds != null && productIds.Any())
            {
                _products = _products.Where(p => productIds.Contains(p.Id)).ToList();
            }
        }

        /// <summary>
        /// Compatibility overload matching the old BarcodeLabelsReport
        /// signature. The Product model has no category association, so
        /// <paramref name="categoryId"/> cannot be applied yet (same
        /// limitation as the XtraReport version).
        /// </summary>
        public Task PopulateAsync(
            List<int>? productIds,
            int? categoryId,
            bool activeOnly = true,
            CancellationToken cancellationToken = default)
        {
            _ = categoryId;
            return PopulateAsync(productIds, activeOnly, cancellationToken);
        }

        /// <summary>Builds the printable document from populated products.</summary>
        public LabelSheetDocument CreateDocument()
        {
            var items = _products.Select(ToLabelItem).ToList();
            return new LabelSheetDocument(Template, items);
        }

        /// <summary>Populates, then shows the native print-preview dialog.</summary>
        public async Task ShowPreviewAsync(
            IWin32Window? owner,
            List<int>? productIds = null,
            bool activeOnly = true,
            CancellationToken cancellationToken = default)
        {
            await PopulateAsync(productIds, activeOnly, cancellationToken);
            ReportPrintHost.ShowPreview(owner, CreateDocument());
        }

        /// <summary>Shows preview for already-populated products.</summary>
        public void ShowPreview(IWin32Window? owner)
        {
            ReportPrintHost.ShowPreview(owner, CreateDocument());
        }

        /// <summary>Shows the printer-picker dialog for populated products.</summary>
        public void Print(IWin32Window? owner)
        {
            ReportPrintHost.Print(owner, CreateDocument());
        }

        private static LabelItem ToLabelItem(Product product)
        {
            // Prefer the scanned barcode; fall back to SKU, then Id, so a
            // label always carries a scannable Code 128 value.
            string code = FirstEncodable(product.Barcode, product.Sku)
                ?? product.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);

            return new LabelItem(
                Name: product.Name,
                Code: code,
                Sku: product.Sku,
                PriceText: $"K {product.Price:N0}");
        }

        private static string? FirstEncodable(params string?[] candidates)
        {
            foreach (string? candidate in candidates)
            {
                if (Code128.CanEncode(candidate?.Trim()))
                {
                    return candidate!.Trim();
                }
            }

            return null;
        }
    }
}
