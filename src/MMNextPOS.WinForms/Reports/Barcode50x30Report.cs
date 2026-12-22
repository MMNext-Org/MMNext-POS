using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// 50x30 mm product barcode labels on an A4 sheet.
    /// Template-engine report (see REPORTS-MIGRATION.md); layout is the
    /// <see cref="LabelTemplate"/> below, data/printing live in
    /// <see cref="BarcodeLabelReportBase"/>.
    /// </summary>
    public class Barcode50x30Report : BarcodeLabelReportBase
    {
        public Barcode50x30Report(IProductService productService)
            : base(productService, new LabelTemplate("Barcode Labels - 50x30 mm", 50f, 30f))
        {
        }
    }
}
