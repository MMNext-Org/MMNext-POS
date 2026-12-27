using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Reports;
using MMNextPOS.WinForms.Reports.Engine;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Reports viewer — commercial POS report centre. Reports are
    /// grouped by their menu category (sales / purchase / inventory /
    /// financial) with a live name-or-code search, a parameter summary
    /// strip for the selected report, and touch-size colour-coded
    /// actions (open, print, PDF, CSV). Template-engine reports preview
    /// in the native print-preview dialog; unmapped reports show a
    /// parameter summary here with print/PDF/CSV export. All colours
    /// come from <see cref="BrandTheme"/> so the 5 themes keep working,
    /// and every caption is an English dictionary key that
    /// <see cref="FormLocalizer"/> translates to Myanmar.
    /// </summary>
    public partial class ReportsViewerForm : AsyncFormBase
    {
        private readonly IReportService _reportService;
        private readonly IServiceProvider _serviceProvider;
        private IReportDocument? _currentDocument;
        private string _currentReportName = string.Empty;
        private Dictionary<string, object> _currentParameters = new();
        private byte[] _currentReportBytes = Array.Empty<byte>();

        private List<ReportMenus> _allReports = new();
        private bool _suppressFilterEvents;

        private NativeComboBoxEdit _categorySelector = null!;
        private NativeTextEdit _searchBox = null!;
        private NativeComboBoxEdit _reportSelector = null!;
        private NativeLabel _subtitleLabel = null!;
        private NativeLabel _reportCountLabel = null!;
        private NativeLabel _infoCategoryValue = null!;
        private NativeLabel _infoCodeValue = null!;
        private NativeLabel _infoParametersValue = null!;
        private TextBox _previewBox = null!;
        private NativeButton _openButton = null!;
        private NativeButton _printButton = null!;
        private NativeButton _exportPdfButton = null!;
        private NativeButton _exportExcelButton = null!;
        private NativeButton _refreshButton = null!;
        private NativeLabel _statusLabel = null!;
        private string _lastStatus = "Ready";

        /// <summary>
        /// Maps report codes to their corresponding report types and required services for instantiation.
        /// </summary>
        private static readonly Dictionary<string, ReportTypeInfo> ReportTypeMap = new(StringComparer.OrdinalIgnoreCase)
        {
            ["SALE_RECEIPT"] = new ReportTypeInfo(
                typeof(SaleReceiptReport),
                new[] { typeof(ISalesService), typeof(IProductService), typeof(ICustomerService), typeof(ITranslationService) },
                (report, parameters, ct) => ((SaleReceiptReport)report).PopulateAsync(
                    Convert.ToInt32(parameters["EntityId"]), ct)),

            ["DAILY_SALE_SUMMARY"] = new ReportTypeInfo(
                typeof(DailySaleSummaryReport),
                new[] { typeof(ISalesService), typeof(IProductService), typeof(ICustomerService) },
                (report, parameters, ct) => ((DailySaleSummaryReport)report).PopulateAsync(
                    Convert.ToDateTime(parameters["DateFrom"]), ct)),

            ["PROFIT_LOSS"] = new ReportTypeInfo(
                typeof(ProfitLossReport),
                new[] { typeof(IReportService), typeof(ILocationService) },
                (report, parameters, ct) => ((ProfitLossReport)report).PopulateAsync(
                    Convert.ToInt32(parameters["LocationId"]),
                    Convert.ToDateTime(parameters["DateFrom"]),
                    Convert.ToDateTime(parameters["DateTo"]),
                    ct)),

            ["CASH_FLOW"] = new ReportTypeInfo(
                typeof(CashFlowReport),
                new[] { typeof(IReportService), typeof(ILocationService) },
                (report, parameters, ct) => ((CashFlowReport)report).PopulateAsync(
                    Convert.ToInt32(parameters["LocationId"]),
                    Convert.ToDateTime(parameters["DateFrom"]),
                    Convert.ToDateTime(parameters["DateTo"]),
                    ct)),

            ["OUTSTANDING"] = new ReportTypeInfo(
                typeof(OutstandingReport),
                new[] { typeof(IOutstandingService), typeof(ILocationService) },
                (report, parameters, ct) => ((OutstandingReport)report).PopulateAsync(
                    Convert.ToDateTime(parameters["DateTo"]), ct)),

            ["STOCK_LIST"] = new ReportTypeInfo(
                typeof(StockListReport),
                new[] { typeof(IProductService) },
                (report, parameters, ct) => ((StockListReport)report).PopulateAsync(ct))

            // BARCODE_LABELS is not in this map: barcode labels run on the
            // template engine (Reports/REPORTS-MIGRATION.md) and preview via
            // the native print-preview dialog, handled in
            // LoadSelectedReportAsync. Summary-table reports in this map
            // (all except SALE_RECEIPT) are TableReportBase and also
            // preview natively.
        };

        private record ReportTypeInfo(
            Type ReportType,
            Type[] RequiredServices,
            Func<object, Dictionary<string, object>, CancellationToken, Task> PopulateFunc);

        public ReportsViewerForm(IReportService reportService, IServiceProvider serviceProvider)
        {
            _reportService = reportService ?? throw new ArgumentNullException(nameof(reportService));
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
            InitializeComponent();
            FormLocalizer.LanguageChanged += UpdateDynamicLabels;
        }

        private void InitializeComponent()
        {
            Text = "Reports Viewer";
            Size = new Size(1200, 840);
            MinimumSize = new Size(1000, 640);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = BrandTheme.Cream;
            ForeColor = BrandTheme.Text;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(12, 8, 12, 8),
                BackColor = BrandTheme.Cream
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));   // header
            mainLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // filter + actions card
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));   // parameter strip
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // preview
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));   // status bar
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            Controls.Add(mainLayout);

            mainLayout.Controls.Add(BuildHeader(), 0, 0);
            mainLayout.Controls.Add(BuildToolbarCard(), 0, 1);
            mainLayout.Controls.Add(BuildParameterStrip(), 0, 2);
            mainLayout.Controls.Add(BuildPreviewCard(), 0, 3);
            mainLayout.Controls.Add(BuildStatusBar(), 0, 4);
        }

        private Panel BuildHeader()
        {
            var header = new Panel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 2, 6, 2),
                BackColor = BrandTheme.Cream
            };
            header.Controls.Add(new NativeLabel
            {
                Text = "Reports Viewer",
                Font = BrandTheme.TitleFont,
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Cream,
                Dock = DockStyle.Top,
                Height = 36,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            });
            _subtitleLabel = new NativeLabel
            {
                Text = "Select a report. Template reports open in print preview.",
                Font = new Font(BrandTheme.FontFamily, 10.5F),
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Cream,
                Dock = DockStyle.Top,
                Height = 26,
                AutoEllipsis = true,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            header.Controls.Add(_subtitleLabel);
            return header;
        }

        private CardPanel BuildToolbarCard()
        {
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 4, 6, 4),
                Padding = new Padding(14, 10, 14, 10),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = true,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = BrandTheme.Surface
            };
            card.Controls.Add(flow);

            // Category filter (report menu ParentCode groups).
            flow.Controls.Add(FilterLabel("Category:"));
            _categorySelector = new NativeComboBoxEdit
            {
                Width = 220,
                Height = CommercialListUi.TouchHeight,
                Margin = new Padding(2, 2, 12, 2),
                Font = new Font(BrandTheme.FontFamily, 11F),
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            BrandTheme.StyleInput(_categorySelector);
            _categorySelector.Properties.Items.Add("All Reports");
            _categorySelector.SelectedIndex = 0;
            _categorySelector.EditValueChanged += (s, e) =>
            {
                if (!_suppressFilterEvents) ApplyReportFilter(loadSelection: false);
            };
            flow.Controls.Add(_categorySelector);

            // Live search over report name / code / description.
            flow.Controls.Add(FilterLabel("Search:"));
            _searchBox = new NativeTextEdit
            {
                Width = 280,
                Height = CommercialListUi.TouchHeight,
                Margin = new Padding(2, 2, 12, 2),
                Font = new Font(BrandTheme.FontFamily, 11F),
                Properties = { NullValuePrompt = "🔍 Report name / code..." }
            };
            BrandTheme.StyleInput(_searchBox);
            _searchBox.EditValueChanged += (s, e) =>
            {
                if (!_suppressFilterEvents) ApplyReportFilter(loadSelection: false);
            };
            flow.Controls.Add(_searchBox);

            _reportCountLabel = new NativeLabel
            {
                Text = "0",
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold),
                ForeColor = BrandTheme.PrimaryDark,
                BackColor = BrandTheme.Blend(BrandTheme.Primary, BrandTheme.Surface, 0.80),
                Size = new Size(120, 40),
                Margin = new Padding(4, 6, 4, 2),
                TextAlign = ContentAlignment.MiddleCenter,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            flow.Controls.Add(_reportCountLabel);
            flow.SetFlowBreak(_reportCountLabel, true);

            // Report picker.
            flow.Controls.Add(FilterLabel("Report:"));
            _reportSelector = new NativeComboBoxEdit
            {
                Width = 420,
                Height = CommercialListUi.TouchHeight,
                Margin = new Padding(2, 2, 12, 2),
                Font = new Font(BrandTheme.FontFamily, 11F),
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            BrandTheme.StyleInput(_reportSelector);
            _reportSelector.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                UpdateDynamicLabels();
                _ = LoadSelectedReportAsync();
            };
            flow.Controls.Add(_reportSelector);
            flow.SetFlowBreak(_reportSelector, true);

            // Touch-size, colour-coded actions.
            _openButton = ActionButton("▶ Open Report", 180, BrandTheme.StylePrimaryButton);
            _openButton.Click += async (s, e) => await LoadSelectedReportAsync();
            flow.Controls.Add(_openButton);

            _printButton = ActionButton("🖨 Print", 150, BrandTheme.StyleSecondaryButton);
            _printButton.Click += (s, e) => PrintReport();
            flow.Controls.Add(_printButton);

            _exportPdfButton = ActionButton("📄 Export PDF", 170, BrandTheme.StyleDangerOutlineButton);
            _exportPdfButton.Click += async (s, e) => await ExportPdfReportAsync();
            flow.Controls.Add(_exportPdfButton);

            _exportExcelButton = ActionButton("📊 Export CSV", 170, BrandTheme.StyleWarningButton);
            _exportExcelButton.Click += async (s, e) => await ExportExcelReportAsync();
            flow.Controls.Add(_exportExcelButton);

            _refreshButton = ActionButton("↻ Refresh", 150, BrandTheme.StyleGhostButton);
            _refreshButton.Click += async (s, e) => await LoadReportsAsync();
            flow.Controls.Add(_refreshButton);

            return card;
        }

        private static NativeLabel FilterLabel(string text) => new()
        {
            Text = text,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            Size = new Size(86, CommercialListUi.TouchHeight),
            Font = new Font(BrandTheme.FontFamily, 10.5F, FontStyle.Bold),
            ForeColor = BrandTheme.Text,
            BackColor = BrandTheme.Surface,
            TextAlign = ContentAlignment.MiddleRight,
            Margin = new Padding(8, 2, 2, 2)
        };

        private static NativeButton ActionButton(string text, int width, Action<NativeButton> style)
        {
            var button = new NativeButton
            {
                Text = text,
                Width = width,
                Height = 52,
                Margin = new Padding(4, 4, 4, 2)
            };
            style(button);
            return button;
        }

        /// <summary>
        /// Read-only summary of the selected report: its category, code
        /// and which parameters opening it will ask for, so the cashier
        /// knows what to expect before the parameter dialog appears.
        /// </summary>
        private CardPanel BuildParameterStrip()
        {
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 4, 6, 4),
                Padding = new Padding(14, 6, 14, 6)
            };
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = BrandTheme.Surface
            };
            card.Controls.Add(flow);

            _infoCategoryValue = AddInfoPair(flow, "Category:", 200);
            _infoCodeValue = AddInfoPair(flow, "Code:", 190);
            _infoParametersValue = AddInfoPair(flow, "Parameters:", 220);
            return card;
        }

        private static NativeLabel AddInfoPair(FlowLayoutPanel flow, string caption, int valueWidth)
        {
            flow.Controls.Add(new NativeLabel
            {
                Text = caption,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(104, 40),
                Font = new Font(BrandTheme.FontFamily, 10.5F, FontStyle.Bold),
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Surface,
                TextAlign = ContentAlignment.MiddleRight,
                Margin = new Padding(8, 2, 2, 2)
            });
            var value = new NativeLabel
            {
                Text = "—",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(valueWidth, 40),
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Margin = new Padding(2, 2, 10, 2)
            };
            flow.Controls.Add(value);
            return value;
        }

        private CardPanel BuildPreviewCard()
        {
            // Native preview surface for unmapped (fallback) reports;
            // template reports open the print-preview dialog instead.
            _previewBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                BorderStyle = BorderStyle.None,
                BackColor = BrandTheme.Surface,
                ForeColor = BrandTheme.Text,
                Font = new Font(BrandTheme.FontFamily, 11F),
                Text = "Select a report. Template reports open in print preview."
            };
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 4, 6, 4),
                Padding = new Padding(16, 14, 16, 14)
            };
            card.Controls.Add(_previewBox);
            return card;
        }

        private Panel BuildStatusBar()
        {
            var panel = new Panel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 2, 6, 2),
                BackColor = BrandTheme.Cream
            };
            _statusLabel = new NativeLabel
            {
                Text = "Ready",
                Dock = DockStyle.Fill,
                Font = new Font(BrandTheme.FontFamily, 10.5F, FontStyle.Bold),
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Cream,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            panel.Controls.Add(_statusLabel);
            return panel;
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            await LoadReportsAsync();
        }

        private async Task LoadReportsAsync()
        {
            await RunAsync(async ct =>
            {
                try
                {
                    SetStatus("Loading reports...");
                    var menus = await _reportService.GetReportMenusAsync(true, ct);

                    void Populate()
                    {
                        _allReports = menus.ToList();
                        BuildCategoryFilter();
                        ApplyReportFilter(loadSelection: true);
                    }

                    if (InvokeRequired)
                    {
                        BeginInvoke(new Action(Populate));
                    }
                    else
                    {
                        Populate();
                    }

                    SetStatus("Ready");
                }
                catch (OperationCanceledException)
                {
                    SetStatus("Cancelled");
                }
                catch (Exception ex)
                {
                    SetStatus($"Error: {ex.Message}");
                    ShowError($"Failed to load reports: {ex.Message}");
                }
            });
        }

        /// <summary>Category combo from the distinct menu ParentCodes, in menu order.</summary>
        private void BuildCategoryFilter()
        {
            var selected = _categorySelector.SelectedItem as string ?? "All Reports";
            _suppressFilterEvents = true;
            try
            {
                _categorySelector.Properties.Items.Clear();
                _categorySelector.Properties.Items.Add("All Reports");
                foreach (var parentCode in _allReports
                             .Select(m => m.ParentCode)
                             .Where(c => !string.IsNullOrWhiteSpace(c))
                             .Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    _categorySelector.Properties.Items.Add(CategoryCaption(parentCode));
                }
                var index = _categorySelector.Properties.Items.IndexOf(selected);
                _categorySelector.SelectedIndex = index >= 0 ? index : 0;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
        }

        /// <summary>
        /// Rebuilds the report picker from the category + search filter.
        /// Filtering never opens a report by itself (that would pop the
        /// parameter dialog while typing); only the initial load and an
        /// explicit picker change / Open Report press do.
        /// </summary>
        private void ApplyReportFilter(bool loadSelection)
        {
            var category = _categorySelector.SelectedItem as string ?? "All Reports";
            var search = _searchBox.Text?.Trim() ?? string.Empty;
            var previousCode = (_reportSelector.SelectedItem as ReportMenuItem)?.Menu.Code;

            var filtered = _allReports
                .Where(m => category == "All Reports" ||
                            string.Equals(CategoryCaption(m.ParentCode), category, StringComparison.Ordinal))
                .Where(m => search.Length == 0 ||
                            m.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                            m.Code.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                            (m.Description ?? string.Empty).Contains(search, StringComparison.OrdinalIgnoreCase))
                .ToList();

            _suppressFilterEvents = true;
            try
            {
                _reportSelector.Properties.Items.Clear();
                foreach (var menu in filtered)
                    _reportSelector.Properties.Items.Add(new ReportMenuItem(menu));

                var keepIndex = filtered.FindIndex(m =>
                    string.Equals(m.Code, previousCode, StringComparison.OrdinalIgnoreCase));
                _reportSelector.SelectedIndex = filtered.Count == 0 ? -1 : Math.Max(keepIndex, 0);
            }
            finally
            {
                _suppressFilterEvents = false;
            }

            UpdateDynamicLabels();
            if (filtered.Count == 0)
                SetStatus("No reports found");
            else if (loadSelection)
                _ = LoadSelectedReportAsync();
        }

        /// <summary>English dictionary caption for a report menu ParentCode group.</summary>
        private static string CategoryCaption(string? parentCode) => parentCode?.Trim().ToUpperInvariant() switch
        {
            "SALES" => "Sales Reports",
            "PURCHASE" => "Purchase Reports",
            "INVENTORY" => "Inventory Reports",
            "REPORT" => "Financial Reports",
            null or "" => "All Reports",
            _ => parentCode.Trim()
        };

        /// <summary>Which parameters opening this report will ask for.</summary>
        private static string ParameterCaption(string reportCode) => reportCode switch
        {
            // Matches GetReportParametersAsync exactly.
            "PROFIT_LOSS" or "CASH_FLOW" or "OUTSTANDING" or "SALE_HISTORY" or "STOCK_MOVEMENT"
                => "Date Range",
            "SALE_RECEIPT" or "SALE_INVOICE" => "Sale",
            "PURCHASE_INVOICE" => "Purchase",
            _ => "No parameters"
        };

        /// <summary>
        /// Re-renders the labels whose text is composed at runtime
        /// (count badge, description subtitle, parameter strip) in the
        /// current language. Deferred so AsyncFormBase's Localize pass
        /// on a language change cannot overwrite them afterwards.
        /// </summary>
        private void UpdateDynamicLabels()
        {
            if (IsDisposed) return;
            if (IsHandleCreated)
            {
                BeginInvoke(new Action(RenderDynamicLabels));
                return;
            }
            RenderDynamicLabels();
        }

        private void RenderDynamicLabels()
        {
            if (IsDisposed || _reportCountLabel == null) return;

            var count = _reportSelector.Properties.Items.Count;
            _reportCountLabel.Text = $"{CommercialListUi.Count(count)} {FormLocalizer.Translate("Reports")}";

            var menu = (_reportSelector.SelectedItem as ReportMenuItem)?.Menu;
            _subtitleLabel.Text = !string.IsNullOrWhiteSpace(menu?.Description)
                ? menu!.Description
                : FormLocalizer.Translate("Select a report. Template reports open in print preview.");
            _infoCategoryValue.Text = menu == null
                ? "—"
                : FormLocalizer.Translate(CategoryCaption(menu.ParentCode));
            _infoCodeValue.Text = menu?.Code ?? "—";
            _infoParametersValue.Text = menu == null
                ? "—"
                : FormLocalizer.Translate(ParameterCaption(menu.Code));
            _statusLabel.Text = FormLocalizer.Translate(_lastStatus);
        }

        private async Task LoadSelectedReportAsync()
        {
            if (_reportSelector.SelectedItem is not ReportMenuItem item) return;

            await RunAsync(async ct =>
            {
                try
                {
                    SetStatus($"Loading {item.Menu.Name}...");

                    var parameters = await GetReportParametersAsync(item.Menu.Code);
                    if (parameters == null)
                    {
                        // User cancelled parameter form
                        if (InvokeRequired)
                        {
                            BeginInvoke(new Action(() => SetStatus("Cancelled")));
                        }
                        else
                        {
                            SetStatus("Cancelled");
                        }
                        return;
                    }

                    // Template-engine reports preview in the native
                    // print-preview dialog.
                    if (string.Equals(item.Menu.Code, "BARCODE_LABELS", StringComparison.OrdinalIgnoreCase))
                    {
                        var barcodeReport = new BarcodeLabelsReport(
                            _serviceProvider.GetRequiredService<IProductService>());
                        await barcodeReport.PopulateAsync(
                            parameters.TryGetValue("ProductIds", out var pid) ? pid as List<int> : null,
                            parameters.TryGetValue("CategoryId", out var cid) ? Convert.ToInt32(cid) : (int?)null,
                            parameters.TryGetValue("ActiveOnly", out var ao) ? Convert.ToBoolean(ao) : true,
                            ct);
                        barcodeReport.ShowPreview(this);
                        SetStatus("Ready");
                        return;
                    }

                    // Try to load the actual report class
                    var report = await CreateAndPopulateReportAsync(item.Menu.Code, parameters, ct);

                    if (report == null)
                    {
                        // Fallback: generate via service and show the
                        // parameter summary in the native preview surface.
                        var reportBytes = await _reportService.GenerateReportAsync(item.Menu.Code, parameters, ct);
                        _currentReportBytes = reportBytes;
                        _currentReportName = item.Menu.Name;
                        _currentParameters = parameters;
                        _currentDocument = CreateFallbackDocument(item.Menu.Name, parameters);
                        ShowFallbackPreview(item.Menu.Name, parameters);
                        SetStatus("Ready");
                        return;
                    }
                    else if (report is TableReportBase tableReport)
                    {
                        // Summary-table reports run on the template engine
                        // and preview natively (REPORTS-MIGRATION.md).
                        tableReport.ShowPreview(this);
                        SetStatus("Ready");
                        return;
                    }
                    else if (report is VoucherReportBase voucherReport)
                    {
                        // Voucher/invoice/receipt reports also run on the
                        // template engine and preview natively.
                        voucherReport.ShowPreview(this);
                        SetStatus("Ready");
                        return;
                    }
                    else
                    {
                        // Every mapped report is a template report today;
                        // anything else is unsupported rather than silently
                        // mis-rendered.
                        ShowError($"Report type {report.GetType().Name} is not supported by the native viewer.");
                        SetStatus("Ready");
                        return;
                    }
                }
                catch (OperationCanceledException)
                {
                    if (InvokeRequired)
                    {
                        BeginInvoke(new Action(() => SetStatus("Cancelled")));
                    }
                    else
                    {
                        SetStatus("Cancelled");
                    }
                }
                catch (Exception ex)
                {
                    if (InvokeRequired)
                    {
                        BeginInvoke(new Action(() =>
                        {
                            SetStatus($"Error: {ex.Message}");
                            ShowError($"Failed to load report: {ex.Message}");
                        }));
                    }
                    else
                    {
                        SetStatus($"Error: {ex.Message}");
                        ShowError($"Failed to load report: {ex.Message}");
                    }
                }
            });
        }

        /// <summary>
        /// Creates and populates the actual report class based on the report code.
        /// </summary>
        private async Task<object?> CreateAndPopulateReportAsync(string reportCode, Dictionary<string, object> parameters, CancellationToken ct)
        {
            if (!ReportTypeMap.TryGetValue(reportCode, out var reportInfo))
            {
                return null;
            }

            try
            {
                // Resolve required services from DI
                var services = reportInfo.RequiredServices
                    .Select(t => _serviceProvider.GetRequiredService(t))
                    .ToArray();

                // Create report instance via reflection
                var report = Activator.CreateInstance(reportInfo.ReportType, services)!;

                // Populate the report with data
                await reportInfo.PopulateFunc(report, parameters, ct);

                return report;
            }
            catch (Exception)
            {
                // Log error in real implementation
                return null;
            }
        }

        /// <summary>
        /// Fallback document for unmapped reports: a parameter summary table
        /// on the template engine (same shape the service generates as PDF).
        /// </summary>
        private static IReportDocument CreateFallbackDocument(string reportName, Dictionary<string, object> parameters)
        {
            var template = new TableTemplate(
                reportName,
                new[]
                {
                    new TableColumn("Parameter", 1.2f, ReportTextAlign.Left),
                    new TableColumn("Value", 2.2f, ReportTextAlign.Left)
                });
            var rows = parameters
                .Select(param => new TableRow(new string?[] { param.Key, param.Value?.ToString() ?? "N/A" }))
                .ToList();
            return new TableReportDocument(
                template,
                new[] { $"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}" },
                rows,
                null,
                new[] { $"Total parameters: {parameters.Count}" });
        }

        private void ShowFallbackPreview(string reportName, Dictionary<string, object> parameters)
        {
            var lines = new List<string>
            {
                reportName,
                $"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                string.Empty
            };
            lines.AddRange(parameters.Select(param => $"{param.Key}: {param.Value?.ToString() ?? "N/A"}"));
            lines.Add(string.Empty);
            lines.Add($"Total parameters: {parameters.Count}");
            var text = string.Join(Environment.NewLine, lines);
            if (InvokeRequired)
                BeginInvoke(new Action(() => _previewBox.Text = text));
            else
                _previewBox.Text = text;
        }

        private async Task<Dictionary<string, object>?> GetReportParametersAsync(string reportCode)
        {
            // Map report codes to parameter forms
            return reportCode switch
            {
                // Date range reports
                "PROFIT_LOSS" or "CASH_FLOW" or "OUTSTANDING" or "SALE_HISTORY" or "STOCK_MOVEMENT" or "DAILY_SALE_SUMMARY"
                    => await ShowDateRangeParameterFormAsync(),

                // Single entity reports
                "SALE_RECEIPT" or "SALE_INVOICE"
                    => await ShowEntityParameterFormAsync("Sale"),

                "PURCHASE_INVOICE"
                    => await ShowEntityParameterFormAsync("Purchase"),

                // Reports with no parameters
                "STOCK_LIST" or "BARCODE_LABELS"
                    => new Dictionary<string, object>(),

                _ => new Dictionary<string, object>()
            };
        }

        private Task<Dictionary<string, object>?> ShowDateRangeParameterFormAsync()
        {
            using var form = new DateRangeParameterForm("Report Parameters", "Report");
            var result = form.ShowDialog(this);
            if (result == DialogResult.OK && form.IsValid)
            {
                return Task.FromResult<Dictionary<string, object>?>(form.GetParameters());
            }
            return Task.FromResult<Dictionary<string, object>?>(null);
        }

        private Task<Dictionary<string, object>?> ShowEntityParameterFormAsync(string entityType)
        {
            using var form = new EntityParameterForm("Report Parameters", entityType);
            var result = form.ShowDialog(this);
            if (result == DialogResult.OK && form.IsValid)
            {
                return Task.FromResult<Dictionary<string, object>?>(form.GetParameters());
            }
            return Task.FromResult<Dictionary<string, object>?>(null);
        }

        private void PrintReport()
        {
            if (_currentDocument == null)
            {
                ShowInfo("Select a report first. Template reports print from their preview dialog.");
                return;
            }
            ReportPrintHost.Print(this, _currentDocument);
        }

        private async Task ExportPdfReportAsync()
        {
            if (_currentDocument == null) { ShowInfo("Select a report first."); return; }

            using var dialog = new SaveFileDialog
            {
                Filter = "PDF Files (*.pdf)|*.pdf",
                FileName = $"{_currentReportName}_{DateTime.Now:yyyyMMdd}.pdf"
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                await RunAsync(ct =>
                {
                    // Prefer the raw report bytes produced by the service (exact
                    // service output); otherwise render the fallback document.
                    if (_currentReportBytes.Length > 0)
                        File.WriteAllBytes(dialog.FileName, _currentReportBytes);
                    else
                        File.WriteAllBytes(dialog.FileName, ReportPdf.ToPdfBytes(_currentDocument));
                    return Task.CompletedTask;
                });

                ShowInfo($"Report exported to {dialog.FileName}");
            }
            catch (OperationCanceledException)
            {
                // Ignore
            }
            catch (Exception ex)
            {
                ShowError($"Export failed: {ex.Message}");
            }
        }

        private async Task ExportExcelReportAsync()
        {
            // CSV (opens in Excel) replaces the old XtraReport XLSX export;
            // there is no free XLSX writer in the native stack.
            if (_currentDocument == null) { ShowInfo("Select a report first."); return; }

            using var dialog = new SaveFileDialog
            {
                Filter = "CSV Files (*.csv)|*.csv",
                FileName = $"{_currentReportName}_{DateTime.Now:yyyyMMdd}.csv"
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                await RunAsync(ct =>
                {
                    var lines = new List<string> { "Parameter,Value" };
                    lines.AddRange(_currentParameters.Select(param =>
                        $"\"{param.Key.Replace("\"", "\"\"")}\",\"{(param.Value?.ToString() ?? "N/A").Replace("\"", "\"\"")}\""));
                    File.WriteAllLines(dialog.FileName, lines);
                    return Task.CompletedTask;
                });

                ShowInfo($"Report exported to {dialog.FileName}");
            }
            catch (OperationCanceledException)
            {
                // Ignore
            }
            catch (Exception ex)
            {
                ShowError($"Export failed: {ex.Message}");
            }
        }

        private void SetStatus(string text)
        {
            if (_statusLabel == null) return;

            void Apply()
            {
                _lastStatus = text;
                _statusLabel.Text = FormLocalizer.Translate(text);
                var loading = text.StartsWith("Loading", StringComparison.Ordinal);
                _statusLabel.ForeColor = text.StartsWith("Error", StringComparison.Ordinal)
                    ? BrandTheme.Danger
                    : loading ? BrandTheme.Primary : BrandTheme.MutedText;
                if (_openButton != null) _openButton.Enabled = !loading;
                if (_refreshButton != null) _refreshButton.Enabled = !loading;
                if (_printButton != null) _printButton.Enabled = !loading;
                if (_exportPdfButton != null) _exportPdfButton.Enabled = !loading;
                if (_exportExcelButton != null) _exportExcelButton.Enabled = !loading;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new Action(Apply));
            }
            else
            {
                Apply();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                FormLocalizer.LanguageChanged -= UpdateDynamicLabels;
            base.Dispose(disposing);
        }

        private class ReportMenuItem
        {
            public ReportMenus Menu { get; }
            public ReportMenuItem(ReportMenus menu) { Menu = menu; }
            public override string ToString() => $"{FormLocalizer.Translate(Menu.Name)} ({Menu.Code})";
        }
    }
}
