using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Reports;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Reports viewer form with DevExpress XtraReport preview and print capabilities.
    /// </summary>
    public partial class ReportsViewerForm : XtraForm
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

        public ReportsViewerForm(IReportService reportService, IServiceProvider serviceProvider)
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
            _exportPdfButton.Click += (s, e) => ExportPdfReport();

            _exportExcelButton = new SimpleButton { Text = "Export Excel", Location = new Point(700, 15), Width = 100, Height = 30 };
            _exportExcelButton.Click += (s, e) => ExportExcelReport();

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
                // Get parameters based on report type
                var parameters = await GetReportParametersAsync(item.Menu.Code);
                if (parameters == null)
                {
                    // User cancelled parameter form
                    return;
                }

                var reportBytes = await _reportService.GenerateReportAsync(item.Menu.Code, parameters);

                // Keep the actual PDF bytes for export; build a dynamic XtraReport
                // for preview since embedded .repx resources are not yet deployed.
                _currentReportBytes = reportBytes;
                _currentReport = new XtraReport
                {
                    Name = item.Menu.Code,
                    DisplayName = item.Menu.Name
                };

                // Add a header band with report title
                var headerBand = new ReportHeaderBand { HeightF = 80f };
                var titleLabel = new XRLabel
                {
                    Text = item.Menu.Name,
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

                _currentReport.Bands.Add(headerBand);

                // Copy existing bands from the stream if it contains layout data,
                // otherwise the dynamic report will use parameter fields below.
                // The reportBytes from GenerateReportAsync contain PDF export of a
                // dynamically generated report, so we recreate the structure here.

                // Add a detail band with parameters
                var detailBand = new DetailBand { HeightF = 25f };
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
                _currentReport.Bands.Add(detailBand);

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
                _currentReport.Bands.Add(footerBand);

                _currentReport.CreateDocument();
                _documentViewer.DocumentSource = _currentReport;
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show(this, $"Failed to load report: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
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

        private void ExportPdfReport()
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
                // Prefer the raw report bytes produced by the service (exact service output),
                // falling back to rendering the dynamic XtraReport to PDF when bytes are empty.
                if (_currentReportBytes.Length > 0)
                    File.WriteAllBytes(dialog.FileName, _currentReportBytes);
                else
                    _currentReport.ExportToPdf(dialog.FileName);

                XtraMessageBox.Show(this, $"Report exported to {dialog.FileName}", "Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show(this, $"Export failed: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ExportExcelReport()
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
                _currentReport.ExportToXlsx(dialog.FileName);
                XtraMessageBox.Show(this, $"Report exported to {dialog.FileName}", "Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show(this, $"Export failed: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
