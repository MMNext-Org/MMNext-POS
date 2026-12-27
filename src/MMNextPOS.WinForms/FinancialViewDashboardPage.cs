using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Financial View Dashboard (ucFinancialView) - commercial P&amp;L
    /// summary for the selected range: revenue, cost of goods (stock
    /// purchases), gross profit, expenses, net profit and margin, plus
    /// customer receivables / supplier payables, a monthly
    /// income-vs-expense chart and monthly / balance breakdown grids.
    /// Every figure comes from the existing sales, purchase, expense
    /// and outstanding services; gross profit and margin are derived
    /// from those same totals.
    /// </summary>
    public partial class FinancialViewDashboardPage : AsyncFormBase
    {
        private readonly ISalesService _salesService;
        private readonly IPurchaseService _purchaseService;
        private readonly IExpenseService _expenseService;
        private readonly IOutstandingService _outstandingService;
        private readonly ICustomerService _customerService;
        private readonly ISupplierService _supplierService;

        private NativeButton _refreshButton = null!;
        private NativeDateEdit _fromDateEdit = null!;
        private NativeDateEdit _toDateEdit = null!;

        private NativeLabel _revenueValue = null!;
        private NativeLabel _cogsValue = null!;
        private NativeLabel _grossProfitValue = null!;
        private NativeLabel _expenseValue = null!;
        private NativeLabel _netProfitValue = null!;
        private NativeLabel _netMarginValue = null!;
        private NativeLabel _receivableValue = null!;
        private NativeLabel _payableValue = null!;

        private CardPanel _monthlyChartPanel = null!;
        private Panel _chartHeader = null!;
        private DataGridView _monthlyGrid = null!;
        private DataGridView _receivablesGrid = null!;
        private DataGridView _payablesGrid = null!;

        private IReadOnlyList<MonthlyRow> _monthlyRows = Array.Empty<MonthlyRow>();
        private readonly System.Windows.Forms.Timer _chartResizeTimer = new() { Interval = 150 };
        private bool _loadInFlight;

        public FinancialViewDashboardPage(
            ISalesService salesService,
            IPurchaseService purchaseService,
            IExpenseService expenseService,
            IOutstandingService outstandingService,
            ICustomerService customerService,
            ISupplierService supplierService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _expenseService = expenseService ?? throw new ArgumentNullException(nameof(expenseService));
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));

            InitializeComponent();

            // Bars are positioned for the current panel size, so redraw
            // (debounced) whenever the embedded page is resized.
            _chartResizeTimer.Tick += (s, e) =>
            {
                _chartResizeTimer.Stop();
                DrawMonthlyChart();
            };
            _monthlyChartPanel.Resize += (s, e) =>
            {
                _chartResizeTimer.Stop();
                _chartResizeTimer.Start();
            };
        }

        private void InitializeComponent()
        {
            Text = "Financial View Dashboard";
            Size = new Size(1280, 860);
            MinimumSize = new Size(1000, 700);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = BrandTheme.Cream;
            ForeColor = BrandTheme.Text;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                Padding = new Padding(12),
                BackColor = BrandTheme.Cream
            };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // toolbar
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));   // P&L KPI row
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));   // net / balances KPI row
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 40));     // monthly chart
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 33));     // monthly grid
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 27));     // receivables / payables
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            Controls.Add(root);

            BuildToolbar(root);
            BuildKpiRows(root);
            BuildChartRow(root);
            BuildMonthlyRow(root);
            BuildBalancesRow(root);
        }

        private void BuildToolbar(TableLayoutPanel root)
        {
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = true,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(14, 8, 14, 8),
                BackColor = BrandTheme.Surface
            };

            flow.Controls.Add(new NativeLabel
            {
                Text = "Financial View Dashboard",
                Font = new Font(BrandTheme.FontFamily, 16F, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Size = new Size(340, CommercialListUi.TouchHeight),
                Margin = new Padding(0, 2, 12, 2),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleLeft
            });

            flow.Controls.Add(ToolbarLabel("From:", 56));
            _fromDateEdit = CreateDateEdit(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-11));
            flow.Controls.Add(_fromDateEdit);

            flow.Controls.Add(ToolbarLabel("To:", 40));
            _toDateEdit = CreateDateEdit(DateTime.Today);
            flow.Controls.Add(_toDateEdit);

            _refreshButton = new NativeButton
            {
                Text = "↻ Refresh",
                Width = 140,
                Height = CommercialListUi.TouchHeight,
                Margin = new Padding(8, 2, 4, 2)
            };
            BrandTheme.StylePrimaryButton(_refreshButton);
            _refreshButton.Click += async (s, e) => await LoadGuardedAsync();
            flow.Controls.Add(_refreshButton);

            flow.Controls.Add(CreatePresetButton("This Month", 150, () =>
            {
                _fromDateEdit.EditValue = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                _toDateEdit.EditValue = DateTime.Today;
            }));
            flow.Controls.Add(CreatePresetButton("This Year", 130, () =>
            {
                _fromDateEdit.EditValue = new DateTime(DateTime.Today.Year, 1, 1);
                _toDateEdit.EditValue = DateTime.Today;
            }));
            flow.Controls.Add(CreatePresetButton("Last 12 Months", 180, () =>
            {
                _fromDateEdit.EditValue = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-11);
                _toDateEdit.EditValue = DateTime.Today;
            }));

            var toolbar = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            toolbar.Controls.Add(flow);
            root.Controls.Add(toolbar, 0, 0);
        }

        private static NativeLabel ToolbarLabel(string text, int width) => new()
        {
            Text = text,
            Size = new Size(width, CommercialListUi.TouchHeight),
            Margin = new Padding(8, 2, 2, 2),
            Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold),
            ForeColor = BrandTheme.Text,
            BackColor = BrandTheme.Surface,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            TextAlign = ContentAlignment.MiddleRight
        };

        private static NativeDateEdit CreateDateEdit(DateTime value)
        {
            var edit = new NativeDateEdit
            {
                Width = 150,
                Height = CommercialListUi.TouchHeight,
                Margin = new Padding(2, 2, 8, 2),
                Properties = { DisplayFormat = { FormatString = "yyyy-MM-dd", FormatType = NativeFormatType.DateTime } }
            };
            edit.EditValue = value;
            BrandTheme.StyleInput(edit);
            return edit;
        }

        private NativeButton CreatePresetButton(string text, int width, Action applyRange)
        {
            var button = new NativeButton
            {
                Text = text,
                Width = width,
                Height = CommercialListUi.TouchHeight,
                Margin = new Padding(4, 2, 4, 2)
            };
            BrandTheme.StyleGhostButton(button);
            button.Click += async (s, e) =>
            {
                applyRange();
                await LoadGuardedAsync();
            };
            return button;
        }

        private void BuildKpiRows(TableLayoutPanel root)
        {
            var pnlRow = CreateKpiRow();
            pnlRow.Controls.Add(CreateKpiCard("Revenue", BrandTheme.Primary, out _revenueValue), 0, 0);
            pnlRow.Controls.Add(CreateKpiCard("Cost of Goods",
                BrandTheme.Blend(BrandTheme.Primary, BrandTheme.Accent, 0.45), out _cogsValue), 1, 0);
            pnlRow.Controls.Add(CreateKpiCard("Gross Profit", BrandTheme.Accent, out _grossProfitValue), 2, 0);
            pnlRow.Controls.Add(CreateKpiCard("Expenses", BrandTheme.Warning, out _expenseValue), 3, 0);
            root.Controls.Add(pnlRow, 0, 1);

            var balancesRow = CreateKpiRow();
            balancesRow.Controls.Add(CreateKpiCard("Net Profit", BrandTheme.Primary, out _netProfitValue), 0, 0);
            balancesRow.Controls.Add(CreateKpiCard("Net Margin",
                BrandTheme.Blend(BrandTheme.Accent, BrandTheme.Primary, 0.35), out _netMarginValue), 1, 0);
            balancesRow.Controls.Add(CreateKpiCard("Receivables",
                BrandTheme.Blend(BrandTheme.Accent, BrandTheme.Primary, 0.35), out _receivableValue), 2, 0);
            balancesRow.Controls.Add(CreateKpiCard("Payables", BrandTheme.Danger, out _payableValue), 3, 0);
            root.Controls.Add(balancesRow, 0, 2);
        }

        private static TableLayoutPanel CreateKpiRow()
        {
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(0, 2, 0, 2),
                BackColor = BrandTheme.Cream
            };
            for (var i = 0; i < 4; i++)
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            return row;
        }

        private static CardPanel CreateKpiCard(string title, Color accent, out NativeLabel valueLabel)
        {
            var card = BrandTheme.CreateKpiCard(title, accent, out valueLabel);
            valueLabel.Font = new Font(BrandTheme.FontFamily, 17F, FontStyle.Bold);
            valueLabel.Text = "—";
            return card;
        }

        private void BuildChartRow(TableLayoutPanel root)
        {
            _monthlyChartPanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 4, 6, 4),
                Padding = new Padding(0)
            };

            _chartHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = BrandTheme.Surface
            };
            _chartHeader.Controls.Add(new NativeLabel
            {
                Text = "Monthly Income vs Expense",
                Font = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Left,
                Width = 420,
                Padding = new Padding(14, 8, 0, 0),
                AutoSizeMode = NativeLabelAutoSizeMode.None
            });
            _chartHeader.Controls.Add(CreateLegendLabel("■ Expense", BrandTheme.Danger));
            _chartHeader.Controls.Add(CreateLegendLabel("■ Income", BrandTheme.Primary));
            _monthlyChartPanel.Controls.Add(_chartHeader);

            root.Controls.Add(_monthlyChartPanel, 0, 3);
        }

        private static NativeLabel CreateLegendLabel(string text, Color color) => new()
        {
            Text = text,
            Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold),
            ForeColor = color,
            BackColor = BrandTheme.Surface,
            Dock = DockStyle.Right,
            Width = 110,
            Padding = new Padding(0, 10, 8, 0),
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            TextAlign = ContentAlignment.MiddleRight
        };

        private CardPanel CreateGridPanel(string title, out DataGridView grid)
        {
            var panel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 4, 6, 4),
                Padding = new Padding(14, 10, 14, 12)
            };

            var titleLabel = new NativeLabel
            {
                Text = title,
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                Dock = DockStyle.Top,
                Height = 28,
                Padding = new Padding(4, 2, 4, 0),
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            panel.Controls.Add(titleLabel);

            grid = NativeGridHelper.CreateListGrid();
            panel.Controls.Add(grid);
            return panel;
        }

        private void BuildMonthlyRow(TableLayoutPanel root)
        {
            root.Controls.Add(CreateGridPanel("Monthly Summary", out _monthlyGrid), 0, 4);
            var monthColumn = CommercialListUi.TextColumn("Month", "Month", 140);
            monthColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _monthlyGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                monthColumn,
                CommercialListUi.MoneyColumn("Income", "Income", 190),
                CommercialListUi.MoneyColumn("Purchase", "Purchase", 190),
                CommercialListUi.MoneyColumn("Expense", "Expense", 190),
                CommercialListUi.MoneyColumn("Net", "Net", 190)
            });
            NativeGridHelper.FinalizeColumns<MonthlyRow>(_monthlyGrid);
            _monthlyGrid.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || _monthlyGrid.Rows[e.RowIndex].DataBoundItem is not MonthlyRow row) return;
                var column = _monthlyGrid.Columns[e.ColumnIndex].DataPropertyName;
                if (column == "Month" && e.CellStyle != null)
                {
                    e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                }
                else if (column == "Income" && e.CellStyle != null)
                {
                    e.CellStyle.ForeColor = BrandTheme.PrimaryText;
                }
                else if (column == "Expense" && e.CellStyle != null)
                {
                    e.CellStyle.ForeColor = BrandTheme.DangerText;
                }
                else if (column == "Net" && e.CellStyle != null)
                {
                    e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    e.CellStyle.ForeColor = row.Net >= 0 ? BrandTheme.PrimaryText : BrandTheme.DangerText;
                }
            };
        }

        private void BuildBalancesRow(TableLayoutPanel root)
        {
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0, 4, 0, 0),
                BackColor = BrandTheme.Cream
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            row.Controls.Add(CreateGridPanel("Customer Receivables", out _receivablesGrid), 0, 0);
            row.Controls.Add(CreateGridPanel("Supplier Payables", out _payablesGrid), 1, 0);
            ConfigureBalanceGrid(_receivablesGrid, "Customer");
            ConfigureBalanceGrid(_payablesGrid, "Supplier");

            root.Controls.Add(row, 0, 5);
        }

        private static void ConfigureBalanceGrid(DataGridView grid, string nameHeader)
        {
            var nameColumn = CommercialListUi.TextColumn("Name", nameHeader, 220);
            nameColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            grid.Columns.AddRange(new DataGridViewColumn[]
            {
                nameColumn,
                CommercialListUi.MoneyColumn("Balance", "Balance", 170),
                CommercialListUi.TextColumn("Transactions", "Transactions", 130)
            });
            NativeGridHelper.FinalizeColumns<BalanceRow>(grid);
            grid.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.CellStyle == null) return;
                var column = grid.Columns[e.ColumnIndex].DataPropertyName;
                if (column == "Balance")
                {
                    e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    e.CellStyle.ForeColor = BrandTheme.DangerText;
                }
                else if (column == "Transactions")
                {
                    e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                }
            };
        }

        public async Task LoadAsync()
        {
            var from = _fromDateEdit.EditValue is DateTime f ? f.Date : DateTime.Today.AddMonths(-11);
            var to = _toDateEdit.EditValue is DateTime t ? t.Date : DateTime.Today;
            if (from > to)
            {
                ShowInfo("From date cannot be after To date.");
                return;
            }

            _refreshButton.Enabled = false;
            try
            {
                await RunAsync(async ct =>
                {
                    var sales = (await _salesService.GetAllAsync(from, to.AddDays(1), null, null, null, ct)).ToList();
                    var purchases = (await _purchaseService.GetAllAsync(ct))
                        .Where(p => p.PurchaseDate >= from && p.PurchaseDate < to.AddDays(1))
                        .ToList();
                    var expenses = (await _expenseService.GetAllAsync(ct))
                        .Where(e => e.ExpenseDate >= from && e.ExpenseDate < to.AddDays(1))
                        .ToList();

                    var revenue = sales.Sum(s => s.TotalAmount);
                    var cogs = purchases.Sum(p => p.TotalAmount);
                    var expenseTotal = expenses.Sum(e => e.Amount);

                    var customerOutstanding = (await _outstandingService.GetAllCustomerOutstandingAsync(ct)).ToList();
                    var supplierOutstanding = (await _outstandingService.GetAllSupplierOutstandingAsync(ct)).ToList();
                    var receivables = customerOutstanding.Where(o => o.Balance > 0).Sum(o => o.Balance);
                    var payables = supplierOutstanding.Where(o => o.Balance > 0).Sum(o => o.Balance);

                    var customers = await _customerService.GetAllAsync(ct);
                    var suppliers = await _supplierService.GetAllAsync(ct);
                    var customerNames = customers.ToDictionary(c => c.Id, c => c.Name);
                    var supplierNames = suppliers.ToDictionary(s => s.Id, s => s.Name);

                    // Monthly breakdown
                    var months = new List<DateTime>();
                    for (var m = new DateTime(from.Year, from.Month, 1); m <= new DateTime(to.Year, to.Month, 1); m = m.AddMonths(1))
                        months.Add(m);

                    var monthlyRows = months.Select(m =>
                    {
                        var income = sales.Where(s => s.SaleDate.Year == m.Year && s.SaleDate.Month == m.Month).Sum(s => s.TotalAmount);
                        var purch = purchases.Where(p => p.PurchaseDate.Year == m.Year && p.PurchaseDate.Month == m.Month).Sum(p => p.TotalAmount);
                        var exp = expenses.Where(e => e.ExpenseDate.Year == m.Year && e.ExpenseDate.Month == m.Month).Sum(e => e.Amount);
                        return new MonthlyRow
                        {
                            Month = m.ToString("yyyy-MM"),
                            Income = income,
                            Purchase = purch,
                            Expense = exp,
                            Net = income - purch - exp
                        };
                    }).ToList();

                    var receivableRows = customerOutstanding
                        .Where(o => o.Balance > 0)
                        .GroupBy(o => o.CustomerId)
                        .Select(g => new BalanceRow
                        {
                            Name = customerNames.TryGetValue(g.Key, out var n) ? n : $"Customer #{g.Key}",
                            Balance = g.Sum(o => o.Balance),
                            Transactions = g.Count()
                        })
                        .OrderByDescending(x => x.Balance)
                        .Take(15)
                        .ToList();

                    var payableRows = supplierOutstanding
                        .Where(o => o.Balance > 0)
                        .GroupBy(o => o.SupplierId)
                        .Select(g => new BalanceRow
                        {
                            Name = supplierNames.TryGetValue(g.Key, out var n) ? n : $"Supplier #{g.Key}",
                            Balance = g.Sum(o => o.Balance),
                            Transactions = g.Count()
                        })
                        .OrderByDescending(x => x.Balance)
                        .Take(15)
                        .ToList();

                    if (InvokeRequired)
                    {
                        BeginInvoke(new Action(() =>
                        {
                            BindDashboard(revenue, cogs, expenseTotal, receivables, payables,
                                monthlyRows, receivableRows, payableRows);
                        }));
                        return;
                    }

                    BindDashboard(revenue, cogs, expenseTotal, receivables, payables,
                        monthlyRows, receivableRows, payableRows);
                });
            }
            finally
            {
                _refreshButton.Enabled = true;
            }
        }

        private void BindDashboard(decimal revenue, decimal cogs, decimal expenseTotal,
            decimal receivables, decimal payables,
            IReadOnlyList<MonthlyRow> monthlyRows,
            IReadOnlyList<BalanceRow> receivableRows,
            IReadOnlyList<BalanceRow> payableRows)
        {
            var grossProfit = revenue - cogs;
            var net = grossProfit - expenseTotal;

            _revenueValue.Text = CommercialListUi.Money(revenue);
            _cogsValue.Text = CommercialListUi.Money(cogs);
            _grossProfitValue.Text = CommercialListUi.Money(grossProfit);
            _grossProfitValue.ForeColor = grossProfit >= 0 ? BrandTheme.Text : BrandTheme.DangerText;
            _expenseValue.Text = CommercialListUi.Money(expenseTotal);

            _netProfitValue.Text = CommercialListUi.Money(net);
            _netProfitValue.ForeColor = net >= 0 ? BrandTheme.PrimaryText : BrandTheme.DangerText;
            _netMarginValue.Text = revenue > 0
                ? (net / revenue * 100m).ToString("0.0") + "%"
                : "—";
            _netMarginValue.ForeColor = net >= 0 ? BrandTheme.PrimaryText : BrandTheme.DangerText;

            _receivableValue.Text = CommercialListUi.Money(receivables);
            _payableValue.Text = CommercialListUi.Money(payables);

            _monthlyRows = monthlyRows;
            DrawMonthlyChart();

            _monthlyGrid.DataSource = new SortableBindingList<MonthlyRow>(monthlyRows);
            _receivablesGrid.DataSource = new SortableBindingList<BalanceRow>(receivableRows);
            _payablesGrid.DataSource = new SortableBindingList<BalanceRow>(payableRows);
        }

        private void DrawMonthlyChart()
        {
            if (_monthlyChartPanel == null || _monthlyChartPanel.IsDisposed) return;
            _monthlyChartPanel.SuspendLayout();
            try
            {
                // Keep the header (title + legend), dispose the rest.
                for (var i = _monthlyChartPanel.Controls.Count - 1; i >= 0; i--)
                {
                    if (!ReferenceEquals(_monthlyChartPanel.Controls[i], _chartHeader))
                        _monthlyChartPanel.Controls[i].Dispose();
                }

                var rows = _monthlyRows;
                if (rows.Count == 0)
                {
                    _monthlyChartPanel.Controls.Add(new NativeLabel
                    {
                        Text = "No financial data in the selected range.",
                        Font = new Font(BrandTheme.FontFamily, 11F),
                        ForeColor = BrandTheme.MutedText,
                        BackColor = BrandTheme.Surface,
                        Location = new Point(20, _chartHeader.Height + 16),
                        AutoSizeMode = NativeLabelAutoSizeMode.None,
                        Size = new Size(440, 24)
                    });
                    return;
                }

                var max = Math.Max(rows.Max(r => r.Income), rows.Max(r => r.Expense));
                if (max <= 0m) max = 1m;

                const float axisWidth = 76f;
                const float rightPadding = 18f;
                const float topPadding = 22f;      // room for value labels
                const float monthLabelHeight = 22f;
                var plotLeft = axisWidth;
                var plotTop = _chartHeader.Height + topPadding;
                var plotWidth = Math.Max(120f, _monthlyChartPanel.Width - axisWidth - rightPadding);
                var plotHeight = Math.Max(60f,
                    _monthlyChartPanel.Height - plotTop - monthLabelHeight - 8f);
                var baseline = plotTop + plotHeight;

                // Gridlines with compact axis values (0 / 25 / 50 / 75 / 100%).
                for (var step = 0; step <= 4; step++)
                {
                    var y = baseline - plotHeight * step / 4f;
                    _monthlyChartPanel.Controls.Add(new Panel
                    {
                        Location = new Point((int)plotLeft, (int)y),
                        Size = new Size((int)plotWidth, step == 0 ? 2 : 1),
                        BackColor = step == 0 ? BrandTheme.MutedText : BrandTheme.Border
                    });
                    _monthlyChartPanel.Controls.Add(new NativeLabel
                    {
                        Text = FormatCompact(max * step / 4m),
                        Font = new Font(BrandTheme.FontFamily, 8.5F),
                        ForeColor = BrandTheme.MutedText,
                        BackColor = BrandTheme.Surface,
                        Location = new Point(4, (int)y - 9),
                        Size = new Size((int)axisWidth - 10, 18),
                        AutoSizeMode = NativeLabelAutoSizeMode.None,
                        TextAlign = ContentAlignment.MiddleRight
                    });
                }

                const float groupGap = 14f;
                const float barGap = 3f;
                var groupWidth = Math.Max(12f, plotWidth / rows.Count - groupGap);
                var barWidth = Math.Max(4f, (groupWidth - barGap) / 2f);
                var showValues = groupWidth >= 64f;

                for (var i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    var x = plotLeft + i * (groupWidth + groupGap)
                        + Math.Max(0f, (plotWidth - rows.Count * (groupWidth + groupGap) + groupGap) / 2f);

                    AddBar(x, barWidth, row.Income, max, plotTop, plotHeight, BrandTheme.Primary, BrandTheme.PrimaryText, showValues);
                    AddBar(x + barWidth + barGap, barWidth, row.Expense, max, plotTop, plotHeight,
                        BrandTheme.Danger, BrandTheme.DangerText, showValues);

                    _monthlyChartPanel.Controls.Add(new NativeLabel
                    {
                        Text = row.Month,
                        Font = new Font(BrandTheme.FontFamily, 8.5F),
                        ForeColor = BrandTheme.MutedText,
                        BackColor = BrandTheme.Surface,
                        Location = new Point((int)x - 8, (int)baseline + 4),
                        Size = new Size((int)groupWidth + 16, 18),
                        AutoSizeMode = NativeLabelAutoSizeMode.None,
                        TextAlign = ContentAlignment.MiddleCenter
                    });
                }
            }
            finally
            {
                _monthlyChartPanel.ResumeLayout();
            }
        }

        private void AddBar(float x, float width, decimal value, decimal max,
            float plotTop, float plotHeight, Color color, Color textColor, bool showValue)
        {
            var height = (float)(value / max) * plotHeight;
            var barHeight = Math.Max(2, (int)height);
            var bar = new NativePanel
            {
                Location = new Point((int)x, (int)(plotTop + plotHeight) - barHeight),
                Size = new Size((int)width, barHeight),
                BorderStyle = BorderStyle.None,
                Appearance = { BackColor = color }
            };
            BrandTheme.ApplyRoundedCorners(bar, 4);
            _monthlyChartPanel.Controls.Add(bar);

            if (showValue && value > 0)
            {
                _monthlyChartPanel.Controls.Add(new NativeLabel
                {
                    Text = FormatCompact(value),
                    Font = new Font(BrandTheme.FontFamily, 8.5F, FontStyle.Bold),
                    ForeColor = textColor,
                    BackColor = BrandTheme.Surface,
                    Location = new Point((int)x - 14, (int)(plotTop + plotHeight) - barHeight - 19),
                    Size = new Size((int)width + 28, 17),
                    AutoSizeMode = NativeLabelAutoSizeMode.None,
                    TextAlign = ContentAlignment.MiddleCenter
                });
            }
        }

        /// <summary>Compact axis/bar value: 950, 12.5K, 3.4M.</summary>
        private static string FormatCompact(decimal value)
        {
            var abs = Math.Abs(value);
            if (abs >= 1_000_000m) return (value / 1_000_000m).ToString("0.#") + "M";
            if (abs >= 1_000m) return (value / 1_000m).ToString("0.#") + "K";
            return value.ToString("#,##0");
        }

        private async Task LoadGuardedAsync()
        {
            if (_loadInFlight) return;
            _loadInFlight = true;
            try { await LoadAsync(); }
            finally { _loadInFlight = false; }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _ = LoadGuardedAsync();
        }

        // Embedded pages (TopLevel = false) never fire OnShown, so the
        // dashboard stayed blank until Refresh was pressed. Load whenever
        // navigation makes the page visible (also refreshes stale figures).
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) _ = LoadGuardedAsync();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _chartResizeTimer.Stop();
                _chartResizeTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class MonthlyRow
        {
            public string Month { get; set; } = string.Empty;
            public decimal Income { get; set; }
            public decimal Purchase { get; set; }
            public decimal Expense { get; set; }
            public decimal Net { get; set; }
        }

        private sealed class BalanceRow
        {
            public string Name { get; set; } = string.Empty;
            public decimal Balance { get; set; }
            public int Transactions { get; set; }
        }
    }
}
