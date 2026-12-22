using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// 30x20 mm barcode labels, three-column stock.
    /// Template-engine report (see REPORTS-MIGRATION.md); layout is the
    /// <see cref="LabelTemplate"/> below, data/printing live in
    /// <see cref="BarcodeLabelReportBase"/>.
    /// </summary>
    public class Barcode30x20ThreeColReport : BarcodeLabelReportBase
    {
        public Barcode30x20ThreeColReport(IProductService productService)
            : base(productService, new LabelTemplate("Barcode Labels - 30x20 mm (3 Column)", 30f, 20f, Columns: 3))
        {
        }
    }
}
