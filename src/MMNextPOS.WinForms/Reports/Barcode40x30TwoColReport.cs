using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// 40x30 mm barcode labels, two-column stock.
    /// Template-engine report (see REPORTS-MIGRATION.md); layout is the
    /// <see cref="LabelTemplate"/> below, data/printing live in
    /// <see cref="BarcodeLabelReportBase"/>.
    /// </summary>
    public class Barcode40x30TwoColReport : BarcodeLabelReportBase
    {
        public Barcode40x30TwoColReport(IProductService productService)
            : base(productService, new LabelTemplate("Barcode Labels - 40x30 mm (2 Column)", 40f, 30f, Columns: 2))
        {
        }
    }
}
