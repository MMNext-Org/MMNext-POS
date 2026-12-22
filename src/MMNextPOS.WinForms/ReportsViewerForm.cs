using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Reports;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Reports viewer form with DevExpress XtraReport preview and print capabilities.
    /// Inherits from AsyncFormBase for cancellation token support and localization.
    /// </summary>
    public partial class ReportsViewerForm : AsyncFormBase
    {
        private readonly IReportService _reportService;
        private readonly IServiceProvider _serviceProvider;
        private XtraReport _currentReport = null!;
        private byte[] _currentReportBytes = Array.Empty<byte>();

        private ComboBoxEdit _reportSelector = null!;
        private DevExpress.XtraPrinting.Preview.DocumentViewer _documentViewer = null!;
        private SimpleButton _printButton = null!;
        private SimpleButton _exportPdfButton = null!;
        private SimpleButton _exportExcelButton = null!;
        private SimpleButton _refreshButton = null!;
        private PanelControl _toolbarPanel = null!;
        private LabelControl _statusLabel = null!;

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
            _toolbarPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
            };

            var reportLabel = new LabelControl
            {
                Text = "Report:",
                Location = new Point(10, 18),
                AutoSizeMode = LabelAutoSizeMode.None,
                Size = new Size(60, 25)
            };
            _reportSelector = new ComboBoxEdit
            {
                Location = new Point(80, 15),
                Width = 300,
                Properties = { TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor }
            };
            _reportSelector.SelectedIndexChanged += (s, e) => _ = LoadSelectedReportAsync();

            _refreshButton = new SimpleButton { Text = "Refresh", Location = new Point(400, 15), Width = 80, Height = 30 };
            _refreshButton.Click += async (s, e) => await LoadSelectedReportAsync();

            _printButton = new SimpleButton { Text = "Print", Location = new Point(500, 15), Width = 80, Height = 30 };
            _printButton.Click += (s, e) => PrintReport();

            _exportPdfButton = new SimpleButton { Text = "Export PDF", Location = new Point(590, 15), Width = 100, Height = 30 };
            _exportPdfButton.Click += async (s, e) => await ExportPdfReportAsync();

            _exportExcelButton = new SimpleButton { Text = "Export Excel", Location = new Point(700, 15), Width = 100, Height = 30 };
            _exportExcelButton.Click += async (s, e) => await ExportExcelReportAsync();

            _toolbarPanel.Controls.Add(reportLabel);
            _toolbarPanel.Controls.Add(_reportSelector);
            _toolbarPanel.Controls.Add(_refreshButton);
            _toolbarPanel.Controls.Add(_printButton);
            _toolbarPanel.Controls.Add(_exportPdfButton);
            _toolbarPanel.Controls.Add(_exportExcelButton);

            mainLayout.Controls.Add(_toolbarPanel, 0, 0);

            // Document Viewer
            _documentViewer = new DevExpress.XtraPrinting.Preview.DocumentViewer
            {
                Dock = DockStyle.Fill
            };
            mainLayout.Controls.Add(_documentViewer, 0, 1);

            // Status bar
            var statusPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
            };
            _statusLabel = new LabelControl
            {
                Text = "Ready",
                Location = new Point(10, 10),
                AutoSizeMode = LabelAutoSizeMode.None,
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

                    // Template-engine reports preview natively instead of
                    // through the XtraReport document viewer.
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
                        // Fallback: generate via service and create dynamic preview
                        var reportBytes = await _reportService.GenerateReportAsync(item.Menu.Code, parameters, ct);
                        _currentReportBytes = reportBytes;
                        _currentReport = CreateFallbackReport(item.Menu.Name, parameters);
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
                        _currentReport = (XtraReport)report;
                        // Generate PDF bytes for export
                        using var stream = new MemoryStream();
                        _currentReport.ExportToPdf(stream);
                        _currentReportBytes = stream.ToArray();
                    }

                    _currentReport.CreateDocument();

                    if (InvokeRequired)
                    {
                        BeginInvoke(new Action(() =>
                        {
                            _documentViewer.DocumentSource = _currentReport;
                            SetStatus("Ready");
                        }));
                    }
                    else
                    {
                        _documentViewer.DocumentSource = _currentReport;
                        SetStatus("Ready");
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
        /// Creates a fallback dynamic report when the actual report class is not available.
        /// </summary>
        private XtraReport CreateFallbackReport(string reportName, Dictionary<string, object> parameters)
        {
            var report = new XtraReport
            {
                Name = reportName,
                DisplayName = reportName
            };

            // Add a header band with report title
            var headerBand = new ReportHeaderBand { HeightF = 80f };
            var titleLabel = new XRLabel
            {
                Text = reportName,
                Font = new System.Drawing.Font("Segoe UI", 18, System.Drawing.FontStyle.Bold),
                LocationF = new System.Drawing.PointF(0, 10),
                SizeF = new System.Drawing.SizeF(727, 40),
                TextAlignment = DevExpress.XtraPrinting.TextAlignment.MiddleCenter
            };
            headerBand.Controls.Add(titleLabel);

            var dateLabel = new XRLabel
            {
                Text = $"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                Font = new System.Drawing.Font("Segoe UI", 10),
                LocationF = new System.Drawing.PointF(0, 50),
                SizeF = new System.Drawing.SizeF(727, 20),
                TextAlignment = DevExpress.XtraPrinting.TextAlignment.MiddleCenter
            };
            headerBand.Controls.Add(dateLabel);

            report.Bands.Add(headerBand);

            // Add a detail band with parameters
            var detailBand = new DetailBand { HeightF = 25f * (parameters.Count + 1) };
            int yPos = 0;
            foreach (var param in parameters)
            {
                var paramLabel = new XRLabel
                {
                    Text = $"{param.Key}: {param.Value?.ToString() ?? "N/A"}",
                    Font = new System.Drawing.Font("Segoe UI", 10),
                    LocationF = new System.Drawing.PointF(50, yPos),
                    SizeF = new System.Drawing.SizeF(600, 22),
                    TextAlignment = DevExpress.XtraPrinting.TextAlignment.MiddleLeft
                };
                detailBand.Controls.Add(paramLabel);
                yPos += 25;
            }
            report.Bands.Add(detailBand);

            // Add a footer with total
            var footerBand = new ReportFooterBand { HeightF = 50f };
            var totalLabel = new XRLabel
            {
                Text = $"Total parameters: {parameters.Count}",
                Font = new System.Drawing.Font("Segoe UI", 10, System.Drawing.FontStyle.Bold),
                LocationF = new System.Drawing.PointF(0, 0),
                SizeF = new System.Drawing.SizeF(727, 30),
                TextAlignment = DevExpress.XtraPrinting.TextAlignment.MiddleCenter
            };
            footerBand.Controls.Add(totalLabel);
            report.Bands.Add(footerBand);

            return report;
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
            if (_currentReport == null) return;
            _currentReport.PrintDialog();
        }

        private async Task ExportPdfReportAsync()
        {
            if (_currentReport == null) return;

            using var dialog = new SaveFileDialog
            {
                Filter = "PDF Files (*.pdf)|*.pdf",
                FileName = $"{_currentReport.DisplayName}_{DateTime.Now:yyyyMMdd}.pdf"
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                await RunAsync(ct =>
    {
        // Prefer the raw report bytes produced by the service (exact service output),
        // falling back to rendering the dynamic XtraReport to PDF when bytes are empty.
        if (_currentReportBytes.Length > 0)
            File.WriteAllBytes(dialog.FileName, _currentReportBytes);
        else
            _currentReport.ExportToPdf(dialog.FileName);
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
            if (_currentReport == null) return;

            using var dialog = new SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"{_currentReport.DisplayName}_{DateTime.Now:yyyyMMdd}.xlsx"
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                await RunAsync(ct =>
    {
        _currentReport.ExportToXlsx(dialog.FileName);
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
