using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// Generic barcode labels (61x25 mm, three per row) with selling price.
    /// Template-engine report (see REPORTS-MIGRATION.md); layout is the
    /// <see cref="LabelTemplate"/> below, data/printing live in
    /// <see cref="BarcodeLabelReportBase"/>.
    /// </summary>
    public class BarcodeLabelsReport : BarcodeLabelReportBase
    {
        public BarcodeLabelsReport(IProductService productService)
            : base(productService, new LabelTemplate("Barcode Labels", 61f, 25.4f, Columns: 3, ShowPrice: true))
        {
        }
    }
}
