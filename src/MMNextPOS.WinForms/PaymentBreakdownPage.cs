using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Payment-method breakdown report (POS standard): tender mix for a
    /// date range (split tenders persist one Payments row per tender, so
    /// this is the true Cash / Card / QR / KBZPay / WavePay split) plus
    /// per-terminal takings for multi-till shops. CSV export included.
    /// </summary>
    public sealed class PaymentBreakdownPage : AsyncFormBase
    {
        private readonly IPaymentService _paymentService;
        private readonly ISalesService _salesService;
        private readonly IPaymentBreakdownService _breakdownService;

        private NativeDateEdit _fromEdit = null!;
        private NativeDateEdit _toEdit = null!;
        private DataGridView _methodGrid = null!;
        private DataGridView _terminalGrid = null!;
        private NativeLabel _totalsLabel = null!;
        private IReadOnlyList<PaymentBreakdownRow> _methodRows = Array.Empty<PaymentBreakdownRow>();
        private IReadOnlyList<TerminalTakingsRow> _terminalRows = Array.Empty<TerminalTakingsRow>();
        private bool _loaded;

        public PaymentBreakdownPage(
            IPaymentService paymentService,
            ISalesService salesService,
            IPaymentBreakdownService breakdownService)
        {
            _paymentService = paymentService ?? throw new ArgumentNullException(nameof(paymentService));
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _breakdownService = breakdownService ?? throw new ArgumentNullException(nameof(breakdownService));

            InitializeComponent();
            Load += async (s, e) => await LoadReportAsync();
            VisibleChanged += async (s, e) =>
            {
                if (Visible && _loaded) await LoadReportAsync();
            };
        }

        private void InitializeComponent()
        {
            Text = "Payment Report";
            BackColor = BrandTheme.Cream;
            ForeColor = BrandTheme.Text;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(16, 14, 16, 10)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));   // header
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));   // date range
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 55F));   // method grid
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 45F));   // terminal grid
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));   // totals

            var header = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(16, 8, 16, 8) };
            var headerLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 6));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            headerLayout.Controls.Add(new NativeLabel
            {
                Text = "Payment Report — ငွေပေးချေမှုအမျိုးအစားအလိုက်",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.PrimaryDark },
                Font = BrandTheme.HeadingFont
            }, 0, 0);
            headerLayout.Controls.Add(BrandTheme.CreateAccentBar(), 0, 1);
            headerLayout.Controls.Add(new NativeLabel
            {
                Text = "Tender mix from split-tender payment rows + takings per terminal.",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.MutedText },
                Font = BrandTheme.BodyFont
            }, 0, 2);
            header.Controls.Add(headerLayout);
            layout.Controls.Add(header, 0, 0);

            var toolbar = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(12, 8, 12, 8) };
            var toolGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1 };
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolGrid.Controls.Add(FieldLabel("From:"), 0, 0);
            _fromEdit = new NativeDateEdit { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 8, 2) };
            _fromEdit.EditValue = DateTime.Today;
            BrandTheme.StyleInput(_fromEdit);
            toolGrid.Controls.Add(_fromEdit, 1, 0);
            toolGrid.Controls.Add(FieldLabel("To:"), 2, 0);
            _toEdit = new NativeDateEdit { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 8, 2) };
            _toEdit.EditValue = DateTime.Today;
            BrandTheme.StyleInput(_toEdit);
            toolGrid.Controls.Add(_toEdit, 3, 0);
            var loadButton = new NativeButton
            {
                Text = "Load Report",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 8, 2),
                Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold)
            };
            BrandTheme.StylePrimaryButton(loadButton);
            loadButton.Click += async (s, e) => await LoadReportAsync();
            toolGrid.Controls.Add(loadButton, 4, 0);
            var exportButton = new NativeButton
            {
                Text = "Export CSV",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 0, 2)
            };
            BrandTheme.StyleSecondaryButton(exportButton);
            exportButton.Click += async (s, e) => await ExportCsvAsync();
            toolGrid.Controls.Add(exportButton, 5, 0);
            toolbar.Controls.Add(toolGrid);
            layout.Controls.Add(toolbar, 0, 1);

            _methodGrid = NativeGridHelper.CreateListGrid();
            _methodGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("Method", "Payment Method", 220),
                NativeGridHelper.TextColumn("PaymentCount", "Payments", 120),
                NativeGridHelper.TextColumn("SaleCount", "Sales", 120),
                NativeGridHelper.TextColumn("TotalAmount", "Total (Ks)", 180, "n0"),
                NativeGridHelper.TextColumn("SharePercent", "Share %", 120, "n1")
            });
            layout.Controls.Add(WrapGrid("By payment method", _methodGrid), 0, 2);

            _terminalGrid = NativeGridHelper.CreateListGrid();
            _terminalGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("TerminalId", "Terminal", 280),
                NativeGridHelper.TextColumn("SaleCount", "Sales", 120),
                NativeGridHelper.TextColumn("SalesTotal", "Sales Total (Ks)", 180, "n0"),
                NativeGridHelper.TextColumn("PaidTotal", "Paid (Ks)", 180, "n0")
            });
            layout.Controls.Add(WrapGrid("By terminal", _terminalGrid), 0, 3);

            _totalsLabel = new NativeLabel
            {
                Text = string.Empty,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Cream,
                Appearance = { ForeColor = BrandTheme.Primary },
                Font = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold),
                Padding = new Padding(4, 10, 0, 0)
            };
            layout.Controls.Add(_totalsLabel, 0, 4);

            Controls.Add(layout);
        }

        private static CardPanel WrapGrid(string caption, DataGridView grid)
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(12, 8, 12, 12) };
            var inner = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            inner.Controls.Add(new NativeLabel
            {
                Text = caption,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.PrimaryDark },
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold)
            }, 0, 0);
            grid.Dock = DockStyle.Fill;
            inner.Controls.Add(grid, 0, 1);
            card.Controls.Add(inner);
            return card;
        }

        private static NativeLabel FieldLabel(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            BackColor = BrandTheme.Surface,
            Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold)
        };

        private (DateTime FromUtc, DateTime ToUtc) RangeUtc()
        {
            var fromLocal = (_fromEdit.EditValue as DateTime?) ?? DateTime.Today;
            var toLocal = (_toEdit.EditValue as DateTime?) ?? DateTime.Today;
            if (toLocal.Date < fromLocal.Date) (fromLocal, toLocal) = (toLocal, fromLocal);
            // Sale/payment dates are stored UTC; the picker shows shop-local days.
            return (fromLocal.Date.ToUniversalTime(), toLocal.Date.AddDays(1).AddTicks(-1).ToUniversalTime());
        }

        private async Task LoadReportAsync()
        {
            try
            {
                SetWaitCursor(true);
                var (fromUtc, toUtc) = RangeUtc();
                var payments = await _paymentService.GetByDateRangeAsync(fromUtc, toUtc, CancellationToken);
                var sales = await _salesService.GetAllAsync(fromUtc, toUtc, null, null, null, CancellationToken);
                _methodRows = _breakdownService.ByMethod(
                    payments.Where(p => string.Equals(p.PaymentType, "Customer", StringComparison.OrdinalIgnoreCase)));
                _terminalRows = _breakdownService.ByTerminal(sales);
                _methodGrid.DataSource = new BindingList<PaymentBreakdownRow>(_methodRows.ToList());
                _terminalGrid.DataSource = new BindingList<TerminalTakingsRow>(_terminalRows.ToList());
                _totalsLabel.Text =
                    $"Total collected: {_methodRows.Sum(r => r.TotalAmount):N0} Ks · " +
                    $"Sales total: {_terminalRows.Sum(r => r.SalesTotal):N0} Ks · " +
                    $"Paid: {_terminalRows.Sum(r => r.PaidTotal):N0} Ks";
                _loaded = true;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load payment report: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task ExportCsvAsync()
        {
            if (_methodRows.Count == 0 && _terminalRows.Count == 0)
            {
                ShowInfo("Load the report first.");
                return;
            }
            using var dialog = new SaveFileDialog
            {
                Filter = "CSV Files|*.csv",
                FileName = $"PaymentBreakdown_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("Payment method,Payments,Sales,Total (Ks),Share %");
                foreach (var r in _methodRows)
                    sb.AppendLine($"{r.Method},{r.PaymentCount},{r.SaleCount},{r.TotalAmount},{r.SharePercent}");
                sb.AppendLine();
                sb.AppendLine("Terminal,Sales,Sales total (Ks),Paid (Ks)");
                foreach (var r in _terminalRows)
                    sb.AppendLine($"{r.TerminalId},{r.SaleCount},{r.SalesTotal},{r.PaidTotal}");
                await File.WriteAllTextAsync(dialog.FileName, sb.ToString(), new UTF8Encoding(true), CancellationToken);
                ShowInfo($"Exported to {dialog.FileName}");
            }
            catch (Exception ex)
            {
                ShowError($"Export failed: {ex.Message}");
            }
        }
    }
}
