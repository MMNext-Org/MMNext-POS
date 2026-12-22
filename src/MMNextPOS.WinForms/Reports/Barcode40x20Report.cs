using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// 40x20 mm product barcode labels on an A4 sheet.
    /// Template-engine report (see REPORTS-MIGRATION.md); layout is the
    /// <see cref="LabelTemplate"/> below, data/printing live in
    /// <see cref="BarcodeLabelReportBase"/>.
    /// </summary>
    public class Barcode40x20Report : BarcodeLabelReportBase
    {
        public Barcode40x20Report(IProductService productService)
            : base(productService, new LabelTemplate("Barcode Labels - 40x20 mm", 40f, 20f))
        {
        }
    }
}
