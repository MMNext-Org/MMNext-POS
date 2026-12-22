using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// 40x30 mm barcode labels on a landscape (rotated) sheet.
    /// Template-engine report (see REPORTS-MIGRATION.md); layout is the
    /// <see cref="LabelTemplate"/> below, data/printing live in
    /// <see cref="BarcodeLabelReportBase"/>.
    /// </summary>
    public class Barcode40x30RotatedReport : BarcodeLabelReportBase
    {
        public Barcode40x30RotatedReport(IProductService productService)
            : base(productService, new LabelTemplate("Barcode Labels - 40x30 mm (Rotated)", 40f, 30f, Landscape: true))
        {
        }
    }
}
