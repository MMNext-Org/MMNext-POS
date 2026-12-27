using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Payment-method breakdown report (POS standard): tender mix for a
    /// date range (split tenders persist one Payments row per tender, so
    /// this is the true Cash / Card / QR / KBZPay / WavePay split) plus
    /// per-terminal takings for multi-till shops. Commercial layout:
    /// tender-mix KPI cards (total collected, cash / non-cash share,
    /// top tender, terminal count), period presets, share bars in both
    /// grids and an unpaid (sales - paid) column per terminal. Every
    /// number derives from the existing breakdown rows; CSV export
    /// included and unchanged.
    /// </summary>
    public sealed class PaymentBreakdownPage : AsyncFormBase
    {
        private readonly IPaymentService _paymentService;
        private readonly ISalesService _salesService;
        private readonly IPaymentBreakdownService _breakdownService;

        private NativeDateEdit _fromEdit = null!;
        private NativeDateEdit _toEdit = null!;
        private NativeButton _loadButton = null!;
        private NativeButton _exportButton = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private DataGridView _methodGrid = null!;
        private DataGridView _terminalGrid = null!;
        private NativeLabel _totalsLabel = null!;
        private IReadOnlyList<PaymentBreakdownRow> _methodRows = Array.Empty<PaymentBreakdownRow>();
        private IReadOnlyList<TerminalTakingsRow> _terminalRows = Array.Empty<TerminalTakingsRow>();
        private decimal _terminalSalesTotal;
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
                RowCount = 6,
                Padding = new Padding(16, 14, 16, 10)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));   // header
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));   // date range + presets
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));  // KPI cards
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
                Text = "Payment Report",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.PrimaryText },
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
            var toolGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 9, RowCount = 1 };
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 50));   // From label
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));  // from date
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));   // To label
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));  // to date
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));   // Today
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));  // This Week
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126));  // This Month
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 136));  // Load Report
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));   // Export CSV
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
            toolGrid.Controls.Add(PresetButton("Today"), 4, 0);
            toolGrid.Controls.Add(PresetButton("This Week"), 5, 0);
            toolGrid.Controls.Add(PresetButton("This Month"), 6, 0);
            _loadButton = new NativeButton
            {
                Text = "Load Report",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 8, 2),
                Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold)
            };
            BrandTheme.StylePrimaryButton(_loadButton);
            _loadButton.Click += async (s, e) => await LoadReportAsync();
            toolGrid.Controls.Add(_loadButton, 7, 0);
            _exportButton = new NativeButton
            {
                Text = "Export CSV",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 0, 2),
                Enabled = false
            };
            BrandTheme.StyleSecondaryButton(_exportButton);
            _exportButton.Click += async (s, e) => await ExportCsvAsync();
            toolGrid.Controls.Add(_exportButton, 8, 0);
            toolbar.Controls.Add(toolGrid);
            layout.Controls.Add(toolbar, 0, 1);

            layout.Controls.Add(CreateKpiStrip(), 0, 2);

            _methodGrid = NativeGridHelper.CreateListGrid();
            _methodGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("Method", "Payment Method", 220),
                NativeGridHelper.TextColumn("PaymentCount", "Payments", 120),
                NativeGridHelper.TextColumn("SaleCount", "Sales", 120),
                NativeGridHelper.TextColumn("TotalAmount", "Total Amount", 180, "n0"),
                NativeGridHelper.TextColumn("SharePercent", "Share %", 160, "n1")
            });
            _methodGrid.CellFormatting += MethodGrid_CellFormatting;
            _methodGrid.CellPainting += Grid_CellPainting;
            layout.Controls.Add(WrapGrid("Tender Mix", _methodGrid), 0, 3);

            _terminalGrid = NativeGridHelper.CreateListGrid();
            _terminalGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("TerminalId", "Terminal", 240),
                NativeGridHelper.TextColumn("SaleCount", "Sales", 100),
                NativeGridHelper.TextColumn("SalesTotal", "Sales Total", 160, "n0"),
                NativeGridHelper.TextColumn("PaidTotal", "Paid Amount", 160, "n0"),
                NativeGridHelper.TextColumn("Unpaid", "Unpaid", 140),
                NativeGridHelper.TextColumn("SharePercent", "Share %", 160)
            });
            _terminalGrid.CellFormatting += TerminalGrid_CellFormatting;
            _terminalGrid.CellPainting += Grid_CellPainting;
            layout.Controls.Add(WrapGrid("Terminal Takings", _terminalGrid), 0, 4);

            _totalsLabel = new NativeLabel
            {
                Text = string.Empty,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Cream,
                Appearance = { ForeColor = BrandTheme.PrimaryText },
                Font = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold),
                Padding = new Padding(4, 10, 0, 0)
            };
            layout.Controls.Add(_totalsLabel, 0, 5);

            Controls.Add(layout);
        }

        private NativeButton PresetButton(string text)
        {
            var button = new NativeButton
            {
                Text = text,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 8, 2),
                Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold)
            };
            BrandTheme.StyleGhostButton(button);
            // Capture the English key: the visible text localizes, and
            // the range is computed at click time, not page creation.
            var preset = text;
            button.Click += async (s, e) =>
            {
                var today = DateTime.Today;
                _fromEdit.EditValue = preset switch
                {
                    "This Week" => today.AddDays(-6),
                    "This Month" => new DateTime(today.Year, today.Month, 1),
                    _ => today
                };
                _toEdit.EditValue = today;
                await LoadReportAsync();
            };
            return button;
        }

        /// <summary>Tender-mix KPI cards, same card style as the list pages.</summary>
        private TableLayoutPanel CreateKpiStrip()
        {
            var cards = new (string Title, Color Accent)[]
            {
                ("Total Collected", BrandTheme.Primary),
                ("Cash Share", BrandTheme.Accent),
                ("Non-Cash Share", BrandTheme.Warning),
                ("Top Tender", BrandTheme.PrimaryDark),
                ("Terminals", BrandTheme.Danger)
            };
            var strip = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = cards.Length,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 8),
                Padding = new Padding(2)
            };
            for (var i = 0; i < cards.Length; i++)
                strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cards.Length));

            _kpiValues = new NativeLabel[cards.Length];
            for (var i = 0; i < cards.Length; i++)
            {
                var card = BrandTheme.CreateKpiCard(cards[i].Title, cards[i].Accent, out var valueLabel);
                valueLabel.Font = new Font(BrandTheme.FontFamily, 16F, FontStyle.Bold);
                valueLabel.Text = "—";
                _kpiValues[i] = valueLabel;
                strip.Controls.Add(card, i, 0);
            }
            return strip;
        }

        private void UpdateKpis()
        {
            if (_kpiValues.Length < 5) return;
            var totalCollected = _methodRows.Sum(r => r.TotalAmount);
            var cashShare = _methodRows
                .Where(r => string.Equals(r.Method, "Cash", StringComparison.OrdinalIgnoreCase))
                .Sum(r => r.SharePercent);
            var top = _methodRows.FirstOrDefault();

            _kpiValues[0].Text = CommercialListUi.Money(totalCollected);
            _kpiValues[1].Text = totalCollected > 0 ? $"{cashShare:0.0}%" : "—";
            _kpiValues[2].Text = totalCollected > 0 ? $"{100m - cashShare:0.0}%" : "—";
            _kpiValues[3].Text = top == null
                ? "—"
                : $"{FormLocalizer.Translate(top.Method)} · {top.SharePercent:0.0}%";
            _kpiValues[4].Text = CommercialListUi.Count(_terminalRows.Count);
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
                Appearance = { ForeColor = BrandTheme.PrimaryText },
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

        private void MethodGrid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _methodGrid.Rows[e.RowIndex].DataBoundItem is not PaymentBreakdownRow row) return;
            var column = _methodGrid.Columns[e.ColumnIndex].DataPropertyName;

            switch (column)
            {
                case "Method":
                    e.Value = FormLocalizer.Translate(row.Method);
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    break;
                case "PaymentCount":
                case "SaleCount":
                    e.Value = row.PaymentCount.ToString("#,##0");
                    if (column == "SaleCount") e.Value = row.SaleCount.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "TotalAmount":
                    e.Value = row.TotalAmount.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
            }
        }

        private void TerminalGrid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _terminalGrid.Rows[e.RowIndex].DataBoundItem is not TerminalTakingsRow row) return;
            var column = _terminalGrid.Columns[e.ColumnIndex].DataPropertyName;

            switch (column)
            {
                case "TerminalId":
                    e.Value = row.TerminalId == "(no terminal)"
                        ? FormLocalizer.Translate("No Terminal")
                        : row.TerminalId;
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    break;
                case "SaleCount":
                    e.Value = row.SaleCount.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "SalesTotal":
                case "PaidTotal":
                    e.Value = (column == "SalesTotal" ? row.SalesTotal : row.PaidTotal).ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "Unpaid":
                    var unpaid = row.SalesTotal - row.PaidTotal;
                    e.Value = unpaid.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                        if (unpaid > 0)
                        {
                            e.CellStyle.ForeColor = BrandTheme.DangerText;
                            e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                        }
                    }
                    break;
            }
        }

        private decimal ShareOf(object? boundItem) => boundItem switch
        {
            PaymentBreakdownRow row => row.SharePercent,
            TerminalTakingsRow row => _terminalSalesTotal > 0
                ? Math.Round(row.SalesTotal / _terminalSalesTotal * 100m, 1, MidpointRounding.ToEven)
                : 0m,
            _ => 0m
        };

        /// <summary>Share % cell with a proportional brand-green bar behind the value.</summary>
        private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || sender is not DataGridView grid) return;
            if (grid.Columns[e.ColumnIndex].DataPropertyName != "SharePercent") return;

            var graphics = e.Graphics;
            if (graphics == null) return;

            var share = ShareOf(grid.Rows[e.RowIndex].DataBoundItem);
            var selected = (e.State & DataGridViewElementStates.Selected) != 0;
            var back = selected
                ? e.CellStyle?.SelectionBackColor ?? BrandTheme.Selection
                : e.CellStyle?.BackColor ?? BrandTheme.Surface;
            var fore = selected
                ? e.CellStyle?.SelectionForeColor ?? BrandTheme.Text
                : e.CellStyle?.ForeColor ?? BrandTheme.Text;

            using (var backBrush = new SolidBrush(back))
                graphics.FillRectangle(backBrush, e.CellBounds);

            var barWidth = (int)((e.CellBounds.Width - 12) *
                Math.Clamp((double)share, 0d, 100d) / 100d);
            if (barWidth > 0)
            {
                using var barBrush = new SolidBrush(
                    BrandTheme.Blend(BrandTheme.Primary, BrandTheme.Surface, 0.55));
                graphics.FillRectangle(barBrush,
                    e.CellBounds.X + 6, e.CellBounds.Y + 8, barWidth, e.CellBounds.Height - 16);
            }

            using (var borderPen = new Pen(BrandTheme.Border))
                graphics.DrawLine(borderPen,
                    e.CellBounds.Left, e.CellBounds.Bottom - 1,
                    e.CellBounds.Right, e.CellBounds.Bottom - 1);

            TextRenderer.DrawText(graphics, $"{share:0.0}%",
                e.CellStyle?.Font ?? Font, e.CellBounds, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            e.Handled = true;
        }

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
                _loadButton.Enabled = false;
                var (fromUtc, toUtc) = RangeUtc();
                var payments = await _paymentService.GetByDateRangeAsync(fromUtc, toUtc, CancellationToken);
                var sales = await _salesService.GetAllAsync(fromUtc, toUtc, null, null, null, CancellationToken);
                _methodRows = _breakdownService.ByMethod(
                    payments.Where(p => string.Equals(p.PaymentType, "Customer", StringComparison.OrdinalIgnoreCase)));
                _terminalRows = _breakdownService.ByTerminal(sales);
                _terminalSalesTotal = _terminalRows.Sum(r => r.SalesTotal);
                _methodGrid.DataSource = new SortableBindingList<PaymentBreakdownRow>(_methodRows.ToList());
                _terminalGrid.DataSource = new SortableBindingList<TerminalTakingsRow>(_terminalRows.ToList());
                UpdateKpis();
                _exportButton.Enabled = _methodRows.Count > 0 || _terminalRows.Count > 0;
                _totalsLabel.Text = _methodRows.Count == 0 && _terminalRows.Count == 0
                    ? FormLocalizer.Translate("No payments in the selected range.")
                    : $"{FormLocalizer.Translate("Total Collected")}: {_methodRows.Sum(r => r.TotalAmount):N0} Ks · " +
                      $"{FormLocalizer.Translate("Total Sales")}: {_terminalSalesTotal:N0} Ks · " +
                      $"{FormLocalizer.Translate("Paid")}: {_terminalRows.Sum(r => r.PaidTotal):N0} Ks";
                _loaded = true;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load payment report: {ex.Message}");
            }
            finally
            {
                _loadButton.Enabled = true;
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
