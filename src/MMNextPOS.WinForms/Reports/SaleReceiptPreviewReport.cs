using System;
using System.Drawing;
using System.Drawing.Printing;
using DevExpress.Drawing.Printing;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>Renders formatted receipt text in the DevExpress preview and print workflow.</summary>
    public sealed class SaleReceiptPreviewReport : XtraReport
    {
        public SaleReceiptPreviewReport(string receiptText, ITranslationService translationService)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(receiptText);
            ArgumentNullException.ThrowIfNull(translationService);

            Name = "rptSaleReceiptPreview";
            DisplayName = "Sale Receipt";
            PageWidth = 300;
            PageHeight = 1169;
            Margins = new Margins(10, 10, 10, 10);
            PaperKind = DXPaperKind.Custom;

            Font = translationService.CurrentLanguage == LanguageType.Myanmar
                ? FontHelper.CreateMyanmarFont(8)
                : new Font("Segoe UI", 8);

            var detailBand = new DetailBand { HeightF = 1100 };
            var receiptLabel = new XRLabel
            {
                Text = receiptText,
                Font = Font,
                LocationF = new PointF(0, 0),
                SizeF = new SizeF(280, 1100),
                Multiline = true,
                WordWrap = true,
                CanGrow = true,
                TextAlignment = TextAlignment.TopLeft
            };
            detailBand.Controls.Add(receiptLabel);
            Bands.Add(detailBand);
        }
    }
}
