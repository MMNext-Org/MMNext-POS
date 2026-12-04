using System;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using DevExpress.Drawing.Printing;
using MMNextPOS.Application.Services;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// သိမ်းဆည်းထားသော ဝယ်ယူပြန်အပ်မှု၏ A4 အစီရင်ခံစာဖြစ်ပြီး ခေါင်းစီးနှင့် လိုင်းတန်ဖိုးများကို မှတ်တမ်းအတိုင်း ဖော်ပြသည်။
    /// </summary>
    public sealed class PurchaseReturnReport : BaseReport
    {
        private readonly IPurchaseReportService _purchaseReportService;
        private readonly XRTable _detailTable;
        private readonly XRLabel _returnNoLabel;
        private readonly XRLabel _returnDateLabel;
        private readonly XRLabel _returnIdLabel;
        private readonly XRLabel _statusLabel;
        private readonly XRLabel _purchaseIdLabel;
        private readonly XRLabel _supplierIdLabel;
        private readonly XRLabel _reasonLabel;
        private readonly XRLabel _notesLabel;
        private readonly XRLabel _totalAmountLabel;

        public PurchaseReturnReport(IPurchaseReportService purchaseReportService)
        {
            _purchaseReportService = purchaseReportService ?? throw new ArgumentNullException(nameof(purchaseReportService));

            Name = "rptPurchaseReturn";
            DisplayName = "ဝယ်ယူပြန်အပ်မှု";
            PageWidth = 827;
            PageHeight = 1169;
            Margins = new Margins(50, 50, 50, 50);
            PaperKind = DXPaperKind.A4;
            Font = new Font("Segoe UI", 9.75f);

            var headerBand = new ReportHeaderBand { HeightF = 285 };
            var detailBand = new DetailBand { HeightF = 30 };
            var footerBand = new ReportFooterBand { HeightF = 70 };
            Bands.Add(headerBand);
            Bands.Add(detailBand);
            Bands.Add(footerBand);

            headerBand.Controls.Add(CreateCompanyHeader(0, 727));
            var title = CreateReportTitle("ဝယ်ယူပြန်အပ်မှု", 84);
            title.Name = "PurchaseReturnTitleLabel";
            headerBand.Controls.Add(title);

            _returnNoLabel = AddHeaderLabel(headerBand, "PurchaseReturnNoLabel", "ပြန်အပ်မှုအမှတ်: ", 130, 0, 350);
            _returnIdLabel = AddHeaderLabel(headerBand, "PurchaseReturnIdLabel", "ပြန်အပ်မှု ID: ", 130, 365, 350);
            _returnDateLabel = AddHeaderLabel(headerBand, "PurchaseReturnDateLabel", "နေ့စွဲ: ", 158, 0, 350);
            _statusLabel = AddHeaderLabel(headerBand, "PurchaseReturnStatusLabel", "အခြေအနေ: ", 158, 365, 350);
            _purchaseIdLabel = AddHeaderLabel(headerBand, "PurchaseReturnPurchaseIdLabel", "မူရင်းဝယ်ယူမှု ID: ", 186, 0, 350);
            _supplierIdLabel = AddHeaderLabel(headerBand, "PurchaseReturnSupplierIdLabel", "ပေးသွင်းသူ ID: ", 186, 365, 350);
            _reasonLabel = AddHeaderLabel(headerBand, "PurchaseReturnReasonLabel", "အကြောင်းရင်း: ", 214, 0, 727, 30);
            _notesLabel = AddHeaderLabel(headerBand, "PurchaseReturnNotesLabel", "မှတ်ချက်: ", 246, 0, 727, 30);

            _detailTable = new XRTable
            {
                Name = "PurchaseReturnDetailTable",
                LocationF = new PointF(0, 0),
                SizeF = new SizeF(727, 30),
                Font = new Font("Segoe UI", 8.5f)
            };
            _detailTable.Rows.Add(CreateDetailRow(new[] { "#", "ကုန်ပစ္စည်း", "အရေအတွက်", "လက်ခံ", "တစ်ခုဈေးနှုန်း", "လိုင်းတန်ဖိုး", "မှတ်ချက်" }, isHeader: true));
            detailBand.Controls.Add(_detailTable);

            var totalCaption = new XRLabel
            {
                Name = "PurchaseReturnTotalCaptionLabel",
                Text = "ပြန်အပ်မှု စုစုပေါင်း:",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(385, 15),
                SizeF = new SizeF(170, 30),
                TextAlignment = TextAlignment.MiddleRight
            };
            _totalAmountLabel = new XRLabel
            {
                Name = "PurchaseReturnTotalValueLabel",
                Text = "",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(560, 15),
                SizeF = new SizeF(167, 30),
                TextAlignment = TextAlignment.MiddleRight
            };
            footerBand.Controls.Add(totalCaption);
            footerBand.Controls.Add(_totalAmountLabel);
        }

        public async Task PopulateAsync(int returnId, CancellationToken cancellationToken = default)
        {
            if (returnId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(returnId), "ဝယ်ယူပြန်အပ်မှု ID သည် သုညထက်ကြီးရပါမည်။");
            }

            var reportJson = await _purchaseReportService
                .GeneratePurchaseReturnReportAsync(returnId, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            using var document = JsonDocument.Parse(reportJson);
            var reportData = document.RootElement;
            var returnDate = reportData.GetProperty("ReturnDate").GetDateTime();

            _returnNoLabel.Text = $"ပြန်အပ်မှုအမှတ်: {ReadText(reportData, "ReturnNo")}";
            _returnIdLabel.Text = $"ပြန်အပ်မှု ID: {returnId.ToString(CultureInfo.InvariantCulture)}";
            _returnDateLabel.Text = $"နေ့စွဲ: {FormatDate(returnDate)}";
            _statusLabel.Text = $"အခြေအနေ: {ReadText(reportData, "Status")}";
            _purchaseIdLabel.Text = $"မူရင်းဝယ်ယူမှု ID: {reportData.GetProperty("PurchaseId").GetInt32().ToString(CultureInfo.InvariantCulture)}";
            _supplierIdLabel.Text = $"ပေးသွင်းသူ ID: {reportData.GetProperty("SupplierId").GetInt32().ToString(CultureInfo.InvariantCulture)}";
            _reasonLabel.Text = $"အကြောင်းရင်း: {ReadOptionalText(reportData, "Reason")}";
            _notesLabel.Text = $"မှတ်ချက်: {ReadOptionalText(reportData, "Notes")}";
            _totalAmountLabel.Text = FormatCurrency(reportData.GetProperty("TotalAmount").GetDecimal());

            var headerRow = _detailTable.Rows[0];
            _detailTable.Rows.Clear();
            _detailTable.Rows.Add(headerRow);

            var lineItems = reportData.GetProperty("LineItems");
            var index = 1;
            foreach (var lineItem in lineItems.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                _detailTable.Rows.Add(CreateDetailRow(new[]
                {
                    index.ToString(CultureInfo.InvariantCulture),
                    ReadText(lineItem, "ProductName"),
                    lineItem.GetProperty("Quantity").GetInt32().ToString(CultureInfo.InvariantCulture),
                    lineItem.GetProperty("ReceivedQuantity").GetInt32().ToString(CultureInfo.InvariantCulture),
                    FormatCurrency(lineItem.GetProperty("UnitPrice").GetDecimal()),
                    // သိမ်းထားသော လိုင်းတန်ဖိုးကိုသာ သုံးပြီး အရေအတွက်နှင့် တစ်ခုဈေးနှုန်းမှ ပြန်မတွက်ပါ။
                    FormatCurrency(lineItem.GetProperty("LineTotal").GetDecimal()),
                    ReadOptionalText(lineItem, "Notes")
                }, isHeader: false));
                index++;
            }

            _detailTable.HeightF = _detailTable.Rows.Count * 30;
        }

        private static XRLabel AddHeaderLabel(
            ReportHeaderBand band,
            string name,
            string text,
            float y,
            float x,
            float width,
            float height = 24)
        {
            var label = new XRLabel
            {
                Name = name,
                Text = text,
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(x, y),
                SizeF = new SizeF(width, height),
                Multiline = true,
                CanGrow = true,
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(label);
            return label;
        }

        private static XRTableRow CreateDetailRow(string[] values, bool isHeader)
        {
            var widths = new[] { 28f, 150f, 48f, 62f, 105f, 105f, 229f };
            var row = new XRTableRow { HeightF = 30 };
            for (var index = 0; index < values.Length; index++)
            {
                var cell = new XRTableCell
                {
                    Text = values[index],
                    WidthF = widths[index],
                    Font = isHeader ? new Font("Segoe UI", 8, FontStyle.Bold) : new Font("Segoe UI", 8),
                    BackColor = isHeader ? Color.FromArgb(0, 122, 204) : Color.White,
                    ForeColor = isHeader ? Color.White : Color.FromArgb(51, 51, 51),
                    Borders = BorderSide.All,
                    BorderColor = isHeader ? Color.White : Color.LightGray,
                    BorderWidth = 1,
                    Padding = new PaddingInfo(4, 4, 3, 3),
                    Multiline = true,
                    TextAlignment = index is 0 or 2 or 3 ? TextAlignment.MiddleCenter : TextAlignment.MiddleLeft
                };
                row.Cells.Add(cell);
            }

            return row;
        }

        private static string ReadText(JsonElement element, string propertyName)
        {
            return element.GetProperty(propertyName).GetString() ?? "—";
        }

        private static string ReadOptionalText(JsonElement element, string propertyName)
        {
            if (!element.TryGetProperty(propertyName, out var property) || property.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                return "—";
            }

            var value = property.GetString();
            return string.IsNullOrWhiteSpace(value) ? "—" : value;
        }
    }
}
