using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Reports;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Reports viewer form: template-engine reports preview in the native
    /// print-preview dialog; unmapped reports show a parameter summary here
    /// with print/PDF/CSV export. Inherits AsyncFormBase for cancellation
    /// token support and localization.
    /// </summary>
    public partial class ReportsViewerForm : AsyncFormBase
    {
        private readonly IReportService _reportService;
        private readonly IServiceProvider _serviceProvider;
        private IReportDocument? _currentDocument;
        private string _currentReportName = string.Empty;
        private Dictionary<string, object> _currentParameters = new();
        private byte[] _currentReportBytes = Array.Empty<byte>();

        private NativeComboBoxEdit _reportSelector = null!;
        private TextBox _previewBox = null!;
        private NativeButton _printButton = null!;
        private NativeButton _exportPdfButton = null!;
        private NativeButton _exportExcelButton = null!;
        private NativeButton _refreshButton = null!;
        private NativePanel _toolbarPanel = null!;
        private NativeLabel _statusLabel = null!;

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
        }

        private void InitializeComponent()
        {
            Text = "Reports Viewer";
            Size = new Size(1200, 800);
            MinimumSize = new Size(1000, 600);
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
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            Controls.Add(mainLayout);

            // Toolbar
            _toolbarPanel = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };

            var reportLabel = new NativeLabel
            {
                Text = "Report:",
                Location = new Point(10, 18),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(60, 25)
            };
            _reportSelector = new NativeComboBoxEdit
            {
                Location = new Point(80, 15),
                Width = 300,
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            _reportSelector.SelectedIndexChanged += (s, e) => _ = LoadSelectedReportAsync();

            _refreshButton = new NativeButton { Text = "Refresh", Location = new Point(400, 15), Width = 80, Height = 30 };
            _refreshButton.Click += async (s, e) => await LoadSelectedReportAsync();

            _printButton = new NativeButton { Text = "Print", Location = new Point(500, 15), Width = 80, Height = 30 };
            _printButton.Click += (s, e) => PrintReport();

            _exportPdfButton = new NativeButton { Text = "Export PDF", Location = new Point(590, 15), Width = 100, Height = 30 };
            _exportPdfButton.Click += async (s, e) => await ExportPdfReportAsync();

            _exportExcelButton = new NativeButton { Text = "Export CSV", Location = new Point(700, 15), Width = 100, Height = 30 };
            _exportExcelButton.Click += async (s, e) => await ExportExcelReportAsync();

            _toolbarPanel.Controls.Add(reportLabel);
            _toolbarPanel.Controls.Add(_reportSelector);
            _toolbarPanel.Controls.Add(_refreshButton);
            _toolbarPanel.Controls.Add(_printButton);
            _toolbarPanel.Controls.Add(_exportPdfButton);
            _toolbarPanel.Controls.Add(_exportExcelButton);

            mainLayout.Controls.Add(_toolbarPanel, 0, 0);

            // Native preview surface for unmapped (fallback) reports;
            // template reports open the print-preview dialog instead.
            _previewBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 10),
                Text = "Select a report. Template reports open in print preview."
            };
            mainLayout.Controls.Add(_previewBox, 0, 1);

            // Status bar
            var statusPanel = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            _statusLabel = new NativeLabel
            {
                Text = "Ready",
                Location = new Point(10, 10),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(400, 25)
            };
            statusPanel.Controls.Add(_statusLabel);

            mainLayout.Controls.Add(statusPanel, 0, 2);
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

                    if (InvokeRequired)
                    {
                        BeginInvoke(new Action(() => PopulateReportSelector(menus)));
                    }
                    else
                    {
                        PopulateReportSelector(menus);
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

        private void PopulateReportSelector(IEnumerable<ReportMenus> menus)
        {
            _reportSelector.Properties.Items.Clear();
            foreach (var menu in menus)
            {
                _reportSelector.Properties.Items.Add(new ReportMenuItem(menu));
            }
            if (_reportSelector.Properties.Items.Count > 0)
                _reportSelector.SelectedIndex = 0;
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
                "PROFIT_LOSS" or "CASH_FLOW" or "OUTSTANDING" or "SALE_HISTORY" or "STOCK_MOVEMENT"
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

            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => _statusLabel.Text = text));
            }
            else
            {
                _statusLabel.Text = text;
            }
        }

        private class ReportMenuItem
        {
            public ReportMenus Menu { get; }
            public ReportMenuItem(ReportMenus menu) { Menu = menu; }
            public override string ToString() => $"{Menu.Name} ({Menu.Code})";
        }
    }
}
