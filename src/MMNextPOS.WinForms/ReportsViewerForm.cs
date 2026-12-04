using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Services;
using MMNextPOS.WinForms.Reports;
using ReportLocation = MMNextPOS.Domain.Models.Location;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Reports viewer form with DevExpress XtraReport preview and print capabilities.
    /// </summary>
    public partial class ReportsViewerForm : XtraForm
    {
        private readonly WinFormsReportService _reportService;
        private readonly IServiceProvider _serviceProvider;
        private XtraReport _currentReport = null!;

        private ComboBoxEdit _reportSelector = null!;
        private DevExpress.XtraPrinting.Preview.DocumentViewer _documentViewer = null!;
        private SimpleButton _printButton = null!;
        private SimpleButton _exportPdfButton = null!;
        private SimpleButton _exportExcelButton = null!;
        private SimpleButton _refreshButton = null!;
        private PanelControl _toolbarPanel = null!;

        public ReportsViewerForm(WinFormsReportService reportService, IServiceProvider serviceProvider)
        {
            _reportService = reportService ?? throw new ArgumentNullException(nameof(reportService));
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
            InitializeComponent();
            LoadReports();
        }

        private void InitializeComponent()
        {
            Text = "Reports Viewer";
            Size = new Size(1200, 800);
            StartPosition = FormStartPosition.CenterParent;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(10)
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

            // Toolbar
            _toolbarPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
            };

            var reportLabel = new LabelControl { Text = "Report:", Location = new Point(10, 18), AutoSizeMode = LabelAutoSizeMode.None, Size = new Size(60, 25) };
            _reportSelector = new ComboBoxEdit
            {
                Location = new Point(80, 15),
                Width = 300,
                Properties = { TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor }
            };
            _reportSelector.SelectedIndexChanged += (s, e) => LoadSelectedReport();

            _refreshButton = new SimpleButton { Text = "Refresh", Location = new Point(400, 15), Width = 80, Height = 30 };
            _refreshButton.Click += (s, e) => LoadSelectedReport();

            _printButton = new SimpleButton { Text = "Print", Location = new Point(500, 15), Width = 80, Height = 30 };
            _printButton.Click += (s, e) => PrintReport();

            _exportPdfButton = new SimpleButton { Text = "Export PDF", Location = new Point(590, 15), Width = 100, Height = 30 };
            _exportPdfButton.Click += (s, e) => ExportReport("PDF");

            _exportExcelButton = new SimpleButton { Text = "Export Excel", Location = new Point(700, 15), Width = 100, Height = 30 };
            _exportExcelButton.Click += (s, e) => ExportReport("Excel");

            _toolbarPanel.Controls.Add(reportLabel);
            _toolbarPanel.Controls.Add(_reportSelector);
            _toolbarPanel.Controls.Add(_refreshButton);
            _toolbarPanel.Controls.Add(_printButton);
            _toolbarPanel.Controls.Add(_exportPdfButton);
            _toolbarPanel.Controls.Add(_exportExcelButton);

            // Document Viewer
            _documentViewer = new DevExpress.XtraPrinting.Preview.DocumentViewer
            {
                Dock = DockStyle.Fill
            };

            // Status bar
            var statusPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
            };
            var statusLabel = new LabelControl
            {
                Text = "Ready",
                Location = new Point(10, 10),
                AutoSizeMode = LabelAutoSizeMode.None,
                Size = new Size(400, 25)
            };
            statusPanel.Controls.Add(statusLabel);

            mainLayout.Controls.Add(_toolbarPanel, 0, 0);
            mainLayout.Controls.Add(_documentViewer, 0, 1);
            mainLayout.Controls.Add(statusPanel, 0, 2);

            Controls.Add(mainLayout);
        }

        private async void LoadReports()
        {
            try
            {
                var menus = await _reportService.GetReportMenusAsync(true);
                _reportSelector.Properties.Items.Clear();
                foreach (var menu in menus)
                {
                    _reportSelector.Properties.Items.Add(new ReportMenuItem(menu));
                }
                if (_reportSelector.Properties.Items.Count > 0)
                    _reportSelector.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show(this, $"Failed to load reports: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async void LoadSelectedReport()
        {
            if (_reportSelector.SelectedItem is not ReportMenuItem item) return;

            try
            {
                if (IsDailySalesSummary(item.Menu))
                {
                    var reportDate = await ShowDailySummaryDateFormAsync();
                    if (!reportDate.HasValue) return;

                    _currentReport = await _reportService.CreatePopulatedReportAsync(
                        item.ReportCode,
                        new Dictionary<string, object> { ["ReportDate"] = reportDate.Value.Date });
                    _currentReport.DisplayName = item.DisplayName;
                    _currentReport.CreateDocument();
                    _documentViewer.DocumentSource = _currentReport;
                    return;
                }

                // Get parameters based on report type
                var parameters = await GetReportParametersAsync(item.ReportCode);
                if (parameters == null)
                {
                    // User cancelled parameter form
                    return;
                }

                _currentReport = await _reportService.CreatePopulatedReportAsync(item.ReportCode, parameters);
                _currentReport.DisplayName = item.DisplayName;
                _currentReport.CreateDocument();
                _documentViewer.DocumentSource = _currentReport;
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show(this, $"Failed to load report: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private Task<DateTime?> ShowDailySummaryDateFormAsync()
        {
            using var form = new Form
            {
                Text = "Daily Sales Summary Date",
                Size = new Size(360, 170),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false
            };
            var datePicker = new DateTimePicker
            {
                Format = DateTimePickerFormat.Short,
                Value = DateTime.Today,
                Width = 150
            };
            var dateRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 48,
                Padding = new Padding(16, 10, 16, 4),
                WrapContents = false
            };
            dateRow.Controls.Add(new Label { Text = "Report date", AutoSize = true, Padding = new Padding(0, 5, 8, 0) });
            dateRow.Controls.Add(datePicker);
            var buttonRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 48,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(8)
            };
            var cancelButton = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 85 };
            var generateButton = new Button { Text = "Generate", DialogResult = DialogResult.OK, Width = 85 };
            buttonRow.Controls.Add(cancelButton);
            buttonRow.Controls.Add(generateButton);
            form.Controls.Add(dateRow);
            form.Controls.Add(buttonRow);
            form.CancelButton = cancelButton;
            form.AcceptButton = generateButton;

            var result = form.ShowDialog(this);
            return Task.FromResult<DateTime?>(result == DialogResult.OK ? datePicker.Value.Date : null);
        }

        private Task<Dictionary<string, object>?> ShowSalesHistoryParameterFormAsync()
        {
            using var form = new Form
            {
                Text = "Sales History Parameters",
                Size = new Size(420, 210),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false
            };
            var fromDatePicker = new DateTimePicker
            {
                Format = DateTimePickerFormat.Short,
                Value = DateTime.Today.AddDays(-30),
                Width = 160
            };
            var toDatePicker = new DateTimePicker
            {
                Format = DateTimePickerFormat.Short,
                Value = DateTime.Today,
                Width = 160
            };
            var parameterLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 2,
                RowCount = 2,
                Height = 100,
                Padding = new Padding(16, 12, 16, 4)
            };
            parameterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            parameterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            parameterLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            parameterLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            parameterLayout.Controls.Add(new Label { Text = "From date", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            parameterLayout.Controls.Add(fromDatePicker, 1, 0);
            parameterLayout.Controls.Add(new Label { Text = "To date", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
            parameterLayout.Controls.Add(toDatePicker, 1, 1);

            var buttonRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 48,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(8)
            };
            var cancelButton = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 85 };
            var generateButton = new Button { Text = "Generate", Width = 85 };
            generateButton.Click += (_, _) =>
            {
                if (fromDatePicker.Value.Date > toDatePicker.Value.Date)
                {
                    XtraMessageBox.Show(this, "From date cannot be after To date.", "Validation Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                form.DialogResult = DialogResult.OK;
            };
            buttonRow.Controls.Add(cancelButton);
            buttonRow.Controls.Add(generateButton);
            form.Controls.Add(parameterLayout);
            form.Controls.Add(buttonRow);
            form.CancelButton = cancelButton;
            form.AcceptButton = generateButton;

            if (form.ShowDialog(this) != DialogResult.OK)
            {
                return Task.FromResult<Dictionary<string, object>?>(null);
            }

            return Task.FromResult<Dictionary<string, object>?>(new Dictionary<string, object>
            {
                ["DateFrom"] = fromDatePicker.Value.Date,
                ["DateTo"] = toDatePicker.Value.Date
            });
        }

        private async Task<Dictionary<string, object>?> ShowStarReorderParameterFormAsync()
        {
            var locations = GetSelectableLocations(
                await _serviceProvider.GetRequiredService<ILocationService>().GetAllAsync());
            if (locations.Count == 0)
            {
                XtraMessageBox.Show(
                    this,
                    "No active locations are available for the reorder report.",
                    "Location required",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return null;
            }

            using var form = new Form
            {
                Text = "Reorder Level Report Parameters",
                Size = new Size(440, 220),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false
            };
            var datePicker = new DateTimePicker
            {
                Format = DateTimePickerFormat.Short,
                Value = DateTime.Today,
                Width = 180
            };
            var locationPicker = new System.Windows.Forms.ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                DataSource = locations,
                DisplayMember = nameof(ReportLocation.Name),
                ValueMember = nameof(ReportLocation.Id),
                Width = 240
            };
            var parameterLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 2,
                RowCount = 2,
                Height = 100,
                Padding = new Padding(16, 12, 16, 4)
            };
            parameterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            parameterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            parameterLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            parameterLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            parameterLayout.Controls.Add(new Label { Text = "As of date", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            parameterLayout.Controls.Add(datePicker, 1, 0);
            parameterLayout.Controls.Add(new Label { Text = "Location", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
            parameterLayout.Controls.Add(locationPicker, 1, 1);

            var buttonRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 48,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(8)
            };
            var cancelButton = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 85 };
            var generateButton = new Button { Text = "Generate", DialogResult = DialogResult.OK, Width = 85 };
            buttonRow.Controls.Add(cancelButton);
            buttonRow.Controls.Add(generateButton);
            form.Controls.Add(parameterLayout);
            form.Controls.Add(buttonRow);
            form.CancelButton = cancelButton;
            form.AcceptButton = generateButton;

            if (form.ShowDialog(this) != DialogResult.OK
                || locationPicker.SelectedItem is not ReportLocation selectedLocation
                || selectedLocation.Id <= 0)
            {
                return null;
            }

            return new Dictionary<string, object>
            {
                ["AsOfDate"] = datePicker.Value.Date,
                ["LocationId"] = selectedLocation.Id
            };
        }

        internal static IReadOnlyList<ReportLocation> GetSelectableLocations(IEnumerable<ReportLocation> locations)
        {
            ArgumentNullException.ThrowIfNull(locations);
            return locations
                .Where(location => location.Id > 0 && location.IsActive)
                .OrderBy(location => location.DisplayOrder)
                .ThenBy(location => location.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        private Task<Dictionary<string, object>?> ShowPurchaseReturnIdParameterFormAsync()
        {
            using var form = new Form
            {
                Text = "ဝယ်ယူပြန်အပ်မှု အစီရင်ခံစာ",
                Size = new Size(380, 175),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false
            };
            var idPicker = new NumericUpDown
            {
                Minimum = 0,
                Maximum = int.MaxValue,
                DecimalPlaces = 0,
                Width = 180,
                Value = 0
            };
            var inputRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 50,
                Padding = new Padding(16, 12, 16, 4),
                WrapContents = false
            };
            inputRow.Controls.Add(new Label { Text = "ဝယ်ယူပြန်အပ်မှု ID", AutoSize = true, Padding = new Padding(0, 5, 8, 0) });
            inputRow.Controls.Add(idPicker);

            var buttonRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 48,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(8)
            };
            var cancelButton = new Button { Text = "မလုပ်တော့", DialogResult = DialogResult.Cancel, Width = 85 };
            var generateButton = new Button { Text = "အစီရင်ခံစာ ထုတ်ရန်", Width = 140 };
            generateButton.Click += (sender, args) =>
            {
                if (idPicker.Value <= 0)
                {
                    MessageBox.Show(this, "ဝယ်ယူပြန်အပ်မှု ID ကို အပေါင်းကိန်းတစ်ခုအဖြစ် ထည့်သွင်းပါ။", "ထည့်သွင်းမှု စစ်ဆေးရန်", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                form.DialogResult = DialogResult.OK;
            };
            buttonRow.Controls.Add(cancelButton);
            buttonRow.Controls.Add(generateButton);
            form.Controls.Add(inputRow);
            form.Controls.Add(buttonRow);
            form.CancelButton = cancelButton;
            form.AcceptButton = generateButton;

            var result = form.ShowDialog(this);
            Dictionary<string, object>? parameters = result == DialogResult.OK
                ? new Dictionary<string, object> { ["PurchaseReturnId"] = decimal.ToInt32(idPicker.Value) }
                : null;
            return Task.FromResult(parameters);
        }

        private static bool IsDailySalesSummary(ReportMenus menu)
        {
            return BuiltInReportRequestParser.TryResolveKind(menu.Code, out var kind)
                && kind == BuiltInReportKind.DailySaleSummary;
        }

        private async Task<Dictionary<string, object>?> GetReportParametersAsync(string reportCode)
        {
            var normalizedReportCode = NormalizeReportCodeForParameterRouting(reportCode);
            // Map report codes to parameter forms
            return normalizedReportCode switch
            {
                "SALE_HISTORY"
                    => await ShowSalesHistoryParameterFormAsync(),

                // Date range reports
                "PROFIT_LOSS" or "CASH_FLOW" or "OUTSTANDING" or "STOCK_MOVEMENT"
                    => await ShowDateRangeParameterFormAsync(),

                "STAR_REORDER"
                    => await ShowStarReorderParameterFormAsync(),

                // Single entity reports
                "SALE_RECEIPT" or "SALE_INVOICE"
                    => await ShowEntityParameterFormAsync("Sale"),

                "PURCHASE_ORDER" or "PURCHASE_INVOICE"
                    => await ShowEntityParameterFormAsync("Purchase"),

                "PURCHASE_RETURN"
                    => await ShowPurchaseReturnIdParameterFormAsync(),

                // Reports with no parameters
                "STOCK_LIST" or "BARCODE_LABELS"
                    => new Dictionary<string, object>(),

                _ => new Dictionary<string, object>()
            };
        }

        internal static string NormalizeReportCodeForParameterRouting(string reportCode)
        {
            var purchaseReturnCode = BuiltInReportRequestParser.NormalizePurchaseReturnCode(reportCode);
            var starReorderCode = BuiltInReportRequestParser.NormalizeStarReorderCode(purchaseReturnCode);
            return BuiltInReportRequestParser.NormalizeSalesHistoryCode(starReorderCode) ?? reportCode;
        }

        private Task<Dictionary<string, object>?> ShowDateRangeParameterFormAsync()
        {
            using var form = _serviceProvider.GetRequiredService<DateRangeParameterForm>();
            var result = form.ShowDialog(this);
            if (result == DialogResult.OK && form.IsValid)
            {
                return Task.FromResult<Dictionary<string, object>?>(form.GetParameters());
            }
            return Task.FromResult<Dictionary<string, object>?>(null);
        }

        private Task<Dictionary<string, object>?> ShowEntityParameterFormAsync(string entityType)
        {
            using var form = _serviceProvider.GetRequiredService<EntityParameterForm>();
            // The form title will be set in constructor
            var result = form.ShowDialog(this);
            if (result == DialogResult.OK && form.IsValid)
            {
                return Task.FromResult<Dictionary<string, object>?>(form.GetParameters());
            }
            return Task.FromResult<Dictionary<string, object>?>(null);
        }

        private void PrintReport()
        {
            if (_currentReport == null) return;
            _currentReport.PrintDialog();
        }

        private void ExportReport(string format)
        {
            if (_currentReport == null) return;

            using var dialog = new SaveFileDialog
            {
                Filter = format == "PDF" ? "PDF Files (*.pdf)|*.pdf" : "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"{_currentReport.DisplayName}_{DateTime.Now:yyyyMMdd}.{format.ToLower()}"
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                if (format == "PDF")
                    _currentReport.ExportToPdf(dialog.FileName);
                else
                    _currentReport.ExportToXlsx(dialog.FileName);

                XtraMessageBox.Show(this, $"Report exported to {dialog.FileName}", "Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show(this, $"Export failed: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        internal class ReportMenuItem
        {
            public ReportMenus Menu { get; }
            public string ReportCode { get; }
            public string DisplayName { get; }

            public ReportMenuItem(ReportMenus menu)
            {
                Menu = menu;
                var hasBuiltInCode = BuiltInReportRequestParser.TryResolveKind(menu.Code, out var codeKind);
                var isPurchaseReturn = hasBuiltInCode && codeKind == BuiltInReportKind.PurchaseReturn;
                var purchaseOrderKind = BuiltInReportKind.PurchaseOrder;
                var isPurchaseOrder = hasBuiltInCode && codeKind == purchaseOrderKind;
                var isStarReorder = hasBuiltInCode && codeKind == BuiltInReportKind.StarReorder;
                var isSalesHistory = hasBuiltInCode && codeKind == BuiltInReportKind.SalesHistory;
                ReportCode = isPurchaseReturn
                    ? "PURCHASE_RETURN"
                    : isPurchaseOrder
                        ? "PURCHASE_ORDER"
                        : isStarReorder
                            ? "STAR_REORDER"
                            : isSalesHistory
                                ? "SALE_HISTORY"
                                : menu.Code;
                DisplayName = isPurchaseReturn
                    ? "Purchase Return"
                    : isPurchaseOrder
                        ? "Purchase Order"
                        : isStarReorder
                            ? "Reorder Level"
                            : isSalesHistory
                                ? "Sale History"
                                : menu.Name;
            }

            public override string ToString() => $"{DisplayName} ({ReportCode})";
        }
    }
}
