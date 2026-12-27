using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public class ExpenseSummaryForm : AsyncFormBase
    {
        private readonly IExpenseSummaryService _summaryService;

        private NativeComboBoxEdit _yearCombo = null!;
        private NativeLookUpEdit _monthCombo = null!;
        private NativeButton _refreshButton = null!;
        private ExpenseChartPanel _chart = null!;
        private DataGridView _categoryGrid = null!;
        private NativeLabel _totalLabel = null!;
        private NativeLabel _countLabel = null!;
        private NativeLabel _avgLabel = null!;

        public ExpenseSummaryForm(IExpenseSummaryService summaryService)
        {
            _summaryService = summaryService ?? throw new ArgumentNullException(nameof(summaryService));
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            Text = "Monthly Expense Summary";
            Size = new Size(1100, 750);
            MinimumSize = new Size(900, 600);
            StartPosition = FormStartPosition.CenterParent;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(15)
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));  // Header/Controls
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 55));    // Chart
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 45));    // Grid

            // Header Panel with Controls
            var headerPanel = new NativePanel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
            var headerLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, Padding = new Padding(5) };
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));

            headerLayout.Controls.Add(new NativeLabel { Text = "Year:", Dock = DockStyle.Fill, Padding = new Padding(0, 8, 10, 0), AutoSizeMode = NativeLabelAutoSizeMode.None }, 0, 0);

            _yearCombo = new NativeComboBoxEdit
            {
                Dock = DockStyle.Fill,
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            var currentYear = DateTime.Today.Year;
            for (int y = currentYear - 5; y <= currentYear + 1; y++)
            {
                _yearCombo.Properties.Items.Add(y);
            }
            _yearCombo.SelectedItem = currentYear;
            _yearCombo.EditValueChanged += (_, _) =>
            {
#pragma warning disable CS4014
                RefreshSummary();
#pragma warning restore CS4014
            };
            headerLayout.Controls.Add(_yearCombo, 1, 0);

            headerLayout.Controls.Add(new NativeLabel { Text = "Month:", Dock = DockStyle.Fill, Padding = new Padding(10, 8, 10, 0), AutoSizeMode = NativeLabelAutoSizeMode.None }, 2, 0);

            _monthCombo = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Month",
                    NullText = "Select month...",
                    ShowHeader = false,
                    TextEditStyle = NativeTextEditStyle.DisableTextEditor
                }
            };
            var monthItems = new List<MonthItem>();
            for (int m = 1; m <= 12; m++)
            {
                monthItems.Add(new MonthItem { Month = m, Name = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(m) });
            }
            _monthCombo.Properties.DataSource = monthItems;
            _monthCombo.EditValue = DateTime.Today.Month;
            _monthCombo.EditValueChanged += (_, _) =>
            {
#pragma warning disable CS4014
                RefreshSummary();
#pragma warning restore CS4014
            };
            headerLayout.Controls.Add(_monthCombo, 3, 0);

            // Summary Labels
            _totalLabel = new NativeLabel { Text = "Total: 0.00", Dock = DockStyle.Fill, Padding = new Padding(10, 8, 0, 0), Appearance = { Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold), ForeColor = Color.DarkBlue }, AutoSizeMode = NativeLabelAutoSizeMode.None };
            headerLayout.Controls.Add(_totalLabel, 4, 0);

            _refreshButton = new NativeButton
            {
                Text = "Refresh",
                Dock = DockStyle.Fill,
                Height = 48,
                Margin = new Padding(10, 10, 0, 0)
            };
            _refreshButton.Click += async (_, _) => await RefreshSummary();
            headerLayout.Controls.Add(_refreshButton, 5, 0);

            headerPanel.Controls.Add(headerLayout);
            mainLayout.Controls.Add(headerPanel, 0, 0);

            // Chart Panel
            var chartPanel = new NativePanel { Dock = DockStyle.Fill };
            _chart = new ExpenseChartPanel { Dock = DockStyle.Fill };
            chartPanel.Controls.Add(_chart);
            mainLayout.Controls.Add(chartPanel, 0, 1);

            // Category Grid Panel
            var gridPanel = new NativePanel { Dock = DockStyle.Fill };
            var gridLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            gridLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            gridLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var gridHeaderLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, Padding = new Padding(5) };
            gridHeaderLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            gridHeaderLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            gridHeaderLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            gridHeaderLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

            _countLabel = new NativeLabel { Text = "Transactions: 0", Dock = DockStyle.Fill, Padding = new Padding(5, 5, 0, 0), AutoSizeMode = NativeLabelAutoSizeMode.None };
            _avgLabel = new NativeLabel { Text = "Avg/Transaction: 0.00", Dock = DockStyle.Fill, Padding = new Padding(5, 5, 0, 0), AutoSizeMode = NativeLabelAutoSizeMode.None };
            var exportButton = new NativeButton { Text = "Export to CSV", Dock = DockStyle.Fill, Height = 48 };
            exportButton.Click += OnExportCsv;

            gridHeaderLayout.Controls.Add(_countLabel, 0, 0);
            gridHeaderLayout.Controls.Add(_avgLabel, 1, 0);
            gridHeaderLayout.Controls.Add(new NativeLabel(), 2, 0);
            gridHeaderLayout.Controls.Add(exportButton, 3, 0);

            gridLayout.Controls.Add(gridHeaderLayout, 0, 0);

            _categoryGrid = NativeGridHelper.CreateListGrid();
            SetupCategoryGrid();

            gridLayout.Controls.Add(_categoryGrid, 0, 1);
            gridPanel.Controls.Add(gridLayout);
            mainLayout.Controls.Add(gridPanel, 0, 2);

            Controls.Add(mainLayout);
            Load += OnFormLoad;
        }

        private class MonthItem
        {
            public int Month { get; set; }
            public string Name { get; set; } = string.Empty;
        }

        private void SetupCategoryGrid()
        {
            _categoryGrid.Columns.Clear();
            _categoryGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("ExpenseTypeName", "Category", 200),
                NativeGridHelper.TextColumn("Count", "Count", 80),
                NativeGridHelper.TextColumn("Amount", "Amount", 130, "N2"),
                NativeGridHelper.TextColumn("Percentage", "% of Total", 100, "N2")
            });
            NativeGridHelper.FinalizeColumns<ExpenseCategorySummary>(_categoryGrid);
            // Count was centre-aligned in the DevExpress grid (FinalizeColumns right-aligns numerics).
            _categoryGrid.Columns["Count"].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        }

        private async void OnFormLoad(object? sender, EventArgs e)
        {
            await RefreshSummary();
        }

        private async Task RefreshSummary()
        {
            if (_yearCombo.SelectedItem == null || _monthCombo.EditValue == null) return;

            int year = (int)_yearCombo.SelectedItem;
            int month = (int)_monthCombo.EditValue;

            try
            {
                SetWaitCursor(true);

                // Get monthly summary
                var summary = await _summaryService.GetMonthlySummaryAsync(year, month, CancellationToken);

                // Update summary labels
                _totalLabel.Text = $"Total: {summary.TotalAmount:N2}";
                _countLabel.Text = $"Transactions: {summary.TransactionCount}";
                _avgLabel.Text = summary.TransactionCount > 0
                    ? $"Avg/Transaction: {summary.TotalAmount / summary.TransactionCount:N2}"
                    : "Avg/Transaction: 0.00";

                // Update category grid
                _categoryGrid.DataSource = new SortableBindingList<ExpenseCategorySummary>(summary.Categories);
                NativeGridHelper.BestFitColumns(_categoryGrid);

                // Update chart with yearly data
                await UpdateYearlyChart(year);
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load expense summary: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task UpdateYearlyChart(int year)
        {
            try
            {
                var yearlyData = await _summaryService.GetYearlySummaryAsync(year, CancellationToken);
                _chart.SetData(yearlyData
                    .Select(m => (m.MonthName, m.TotalAmount, m.TransactionCount))
                    .ToList());
            }
            catch (Exception ex)
            {
                // Don't show error for chart - it's secondary
                System.Diagnostics.Debug.WriteLine($"Chart update failed: {ex.Message}");
            }
        }

        private void OnExportCsv(object? sender, EventArgs e)
        {
            if (_categoryGrid.Rows.Count == 0)
            {
                ShowInfo("No data to export.");
                return;
            }

            using var saveDialog = new SaveFileDialog
            {
                Filter = "CSV Files (*.csv)|*.csv",
                FileName = $"ExpenseSummary_{DateTime.Today:yyyyMMdd}.csv"
            };

            if (saveDialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                var lines = new List<string>
                {
                    "Category,Count,Amount,Percentage"
                };

                foreach (DataGridViewRow gridRow in _categoryGrid.Rows)
                {
                    if (gridRow.DataBoundItem is not ExpenseCategorySummary row) continue;

                    var category = row.ExpenseTypeName;
                    var count = row.Count.ToString();
                    var amount = row.Amount.ToString();
                    var pct = row.Percentage.ToString();

                    lines.Add($"\"{category}\",{count},{amount},{pct}");
                }

                System.IO.File.WriteAllLines(saveDialog.FileName, lines);
                ShowInfo($"Exported to {saveDialog.FileName}");
            }
            catch (Exception ex)
            {
                ShowError($"Export failed: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Native owner-drawn replacement for the DevExpress ChartControl:
    /// monthly expense bars (amount, value labels) with a transaction-count
    /// line on its own scale, title and legend.
    /// </summary>
    internal sealed class ExpenseChartPanel : Panel
    {
        private List<(string Month, decimal Amount, int Count)> _data = new();

        public ExpenseChartPanel()
        {
            DoubleBuffered = true;
            BackColor = BrandTheme.Surface;
        }

        public void SetData(List<(string Month, decimal Amount, int Count)> data)
        {
            _data = data ?? new();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            using var titleFont = new Font(BrandTheme.FontFamily, 14, FontStyle.Bold);
            using var font = BrandTheme.CaptionFont;
            using var textBrush = new SolidBrush(BrandTheme.Text);
            var title = "Monthly Expense Trend";
            var titleSize = g.MeasureString(title, titleFont);
            g.DrawString(title, titleFont, textBrush, (Width - titleSize.Width) / 2, 4);

            if (_data.Count == 0)
            {
                g.DrawString("No data", font, textBrush, 10, 40);
                return;
            }

            const int left = 70, right = 50, top = 45, bottom = 55;
            int plotW = Math.Max(10, Width - left - right);
            int plotH = Math.Max(10, Height - top - bottom);
            decimal maxAmount = Math.Max(1m, _data.Max(d => d.Amount));
            int maxCount = Math.Max(1, _data.Max(d => d.Count));

            using var axisPen = new Pen(BrandTheme.Border);
            using var gridPen = new Pen(BrandTheme.Blend(BrandTheme.Border, BrandTheme.Surface, 0.45));
            for (var step = 1; step <= 4; step++)
            {
                var gridY = top + plotH - plotH * step / 4f;
                g.DrawLine(gridPen, left, gridY, left + plotW, gridY);
            }
            g.DrawLine(axisPen, left, top, left, top + plotH);
            g.DrawLine(axisPen, left, top + plotH, left + plotW, top + plotH);
            g.DrawString(maxAmount.ToString("N0"), font, textBrush, 2, top);
            g.DrawString("Amount", font, textBrush, 2, top + plotH / 2);
            g.DrawString(maxCount.ToString("N0"), font, textBrush, left + plotW + 4, top);
            g.DrawString("Count", font, textBrush, left + plotW + 4, top + plotH / 2);

            float slot = (float)plotW / _data.Count;
            float barW = Math.Max(4, slot * 0.55f);
            using var barBrush = new SolidBrush(BrandTheme.Primary);
            using var linePen = new Pen(BrandTheme.Warning, 2.5f);
            using var markerBrush = new SolidBrush(BrandTheme.Warning);
            PointF? previous = null;

            for (int i = 0; i < _data.Count; i++)
            {
                float cx = left + slot * i + slot / 2;
                float barH = Math.Max(3f, (float)(_data[i].Amount / maxAmount) * plotH);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var barPath = BrandTheme.RoundedRect(
                    new Rectangle((int)(cx - barW / 2), (int)(top + plotH - barH), (int)barW, (int)barH), 4))
                {
                    g.FillPath(barBrush, barPath);
                }
                var value = _data[i].Amount.ToString("N0");
                var valueSize = g.MeasureString(value, font);
                g.DrawString(value, font, textBrush, cx - valueSize.Width / 2, top + plotH - barH - valueSize.Height);
                var monthSize = g.MeasureString(_data[i].Month, font);
                g.DrawString(_data[i].Month, font, textBrush, cx - monthSize.Width / 2, top + plotH + 4);

                float lineY = top + plotH - (float)_data[i].Count / maxCount * plotH;
                var point = new PointF(cx, lineY);
                if (previous != null) g.DrawLine(linePen, previous.Value, point);
                g.FillEllipse(markerBrush, cx - 4, lineY - 4, 8, 8);
                previous = point;
            }

            // Legend (bottom centre)
            var legendY = Height - 22;
            g.FillRectangle(barBrush, Width / 2 - 110, legendY + 2, 12, 10);
            g.DrawString("Total Amount", font, textBrush, Width / 2 - 94, legendY);
            g.DrawLine(linePen, Width / 2 + 10, legendY + 7, Width / 2 + 26, legendY + 7);
            g.DrawString("Transaction Count", font, textBrush, Width / 2 + 30, legendY);
        }
    }
}
