using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Financial View Dashboard (ucFinancialView) - revenue, expense, receivable and payable
    /// overview with a monthly income-vs-expense breakdown.
    /// </summary>
    public partial class FinancialViewDashboardPage : AsyncFormBase
    {
        private readonly ISalesService _salesService;
        private readonly IPurchaseService _purchaseService;
        private readonly IExpenseService _expenseService;
        private readonly IOutstandingService _outstandingService;
        private readonly ICustomerService _customerService;
        private readonly ISupplierService _supplierService;

        private SimpleButton _refreshButton = null!;
        private DateEdit _fromDateEdit = null!;
        private DateEdit _toDateEdit = null!;

        private LabelControl _revenueValue = null!;
        private LabelControl _cogsValue = null!;
        private LabelControl _expenseValue = null!;
        private LabelControl _netProfitValue = null!;
        private LabelControl _receivableValue = null!;
        private LabelControl _payableValue = null!;

        private PanelControl _monthlyChartPanel = null!;
        private GridControl _monthlyGrid = null!;
        private GridView _monthlyView = null!;
        private GridControl _receivablesGrid = null!;
        private GridView _receivablesView = null!;
        private GridControl _payablesGrid = null!;
        private GridView _payablesView = null!;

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
        }

        private void InitializeComponent()
        {
            Text = "Financial View Dashboard";
            Size = new Size(1280, 860);
            MinimumSize = new Size(1000, 700);
            StartPosition = FormStartPosition.CenterParent;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(12)
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));   // toolbar
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // KPI tiles (auto-height)
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 40));    // monthly chart
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 35));    // monthly grid
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 25));    // receivables / payables
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            Controls.Add(root);

            BuildToolbar(root);
            BuildKpiRow(root);
            BuildChartRow(root);
            BuildMonthlyRow(root);
            BuildBalancesRow(root);
        }

        private void BuildToolbar(TableLayoutPanel root)
        {
            var panel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
            };

            panel.Controls.Add(new LabelControl
            {
                Text = "Financial View Dashboard",
                Font = new Font("Segoe UI", 16, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 122, 204),
                Location = new Point(0, 12),
                Size = new Size(420, 28),
                AutoSizeMode = LabelAutoSizeMode.None
            });

            panel.Controls.Add(new LabelControl
            {
                Text = "From:",
                Location = new Point(430, 15),
                Size = new Size(38, 22),
                AutoSizeMode = LabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Far } }
            });
            _fromDateEdit = new DateEdit
            {
                Location = new Point(473, 12),
                Width = 130,
                Properties = { DisplayFormat = { FormatString = "yyyy-MM-dd", FormatType = DevExpress.Utils.FormatType.DateTime } }
            };
            _fromDateEdit.EditValue = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-11);
            panel.Controls.Add(_fromDateEdit);

            panel.Controls.Add(new LabelControl
            {
                Text = "To:",
                Location = new Point(610, 15),
                Size = new Size(28, 22),
                AutoSizeMode = LabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Far } }
            });
            _toDateEdit = new DateEdit
            {
                Location = new Point(643, 12),
                Width = 130,
                Properties = { DisplayFormat = { FormatString = "yyyy-MM-dd", FormatType = DevExpress.Utils.FormatType.DateTime } }
            };
            _toDateEdit.EditValue = DateTime.Today;
            panel.Controls.Add(_toDateEdit);

            _refreshButton = new SimpleButton
            {
                Text = "Refresh",
                Location = new Point(785, 10),
                Size = new Size(90, 32)
            };
            _refreshButton.Click += async (s, e) => await LoadAsync();
            panel.Controls.Add(_refreshButton);

            root.Controls.Add(panel, 0, 0);
        }

        private PanelControl CreateKpiCard(string title, Color accent, out LabelControl valueLabel)
        {
            var card = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
                Appearance = { BackColor = Color.White }
            };

            var accentBar = new PanelControl
            {
                Dock = DockStyle.Left,
                Width = 6,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
                Appearance = { BackColor = accent }
            };
            card.Controls.Add(accentBar);

            var titleLabel = new LabelControl
            {
                Text = title,
                Font = new Font("Segoe UI", 10),
                ForeColor = Color.Gray,
                Dock = DockStyle.Top,
                Height = 24,
                Padding = new Padding(12, 8, 12, 0),
                AutoSizeMode = LabelAutoSizeMode.None
            };
            card.Controls.Add(titleLabel);

            valueLabel = new LabelControl
            {
                Text = "-",
                Font = new Font("Segoe UI", 17, FontStyle.Bold),
                ForeColor = accent,
                Dock = DockStyle.Fill,
                Padding = new Padding(12, 0, 12, 8),
                AutoSizeMode = LabelAutoSizeMode.None
            };
            card.Controls.Add(valueLabel);

            return card;
        }

        private void BuildKpiRow(TableLayoutPanel root)
        {
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 6,
                RowCount = 1,
                Padding = new Padding(0, 4, 0, 4)
            };
            for (int i = 0; i < 6; i++)
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 6f));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            row.Controls.Add(CreateKpiCard("Revenue", Color.FromArgb(0, 122, 204), out _revenueValue), 0, 0);
            row.Controls.Add(CreateKpiCard("Cost of Goods", Color.FromArgb(111, 66, 193), out _cogsValue), 1, 0);
            row.Controls.Add(CreateKpiCard("Expenses", Color.FromArgb(255, 138, 101), out _expenseValue), 2, 0);
            row.Controls.Add(CreateKpiCard("Net Profit", Color.FromArgb(40, 167, 69), out _netProfitValue), 3, 0);
            row.Controls.Add(CreateKpiCard("Receivables", Color.FromArgb(23, 162, 184), out _receivableValue), 4, 0);
            row.Controls.Add(CreateKpiCard("Payables", Color.FromArgb(220, 53, 69), out _payableValue), 5, 0);

            root.Controls.Add(row, 0, 1);
        }

        private void BuildChartRow(TableLayoutPanel root)
        {
            _monthlyChartPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
                Padding = new Padding(0, 4, 0, 4)
            };
            _monthlyChartPanel.Controls.Add(new LabelControl
            {
                Text = "Monthly Income vs Expense",
                Font = new Font("Segoe UI", 12, FontStyle.Bold),
                Location = new Point(4, 2),
                Size = new Size(400, 22),
                AutoSizeMode = LabelAutoSizeMode.None
            });
            _monthlyChartPanel.Controls.Add(new LabelControl
            {
                Name = "chartLegendIncome",
                Text = "■ Income",
                Font = new Font("Segoe UI", 8),
                ForeColor = Color.FromArgb(0, 122, 204),
                Location = new Point(430, 4),
                Size = new Size(70, 18),
                AutoSizeMode = LabelAutoSizeMode.None
            });
            _monthlyChartPanel.Controls.Add(new LabelControl
            {
                Name = "chartLegendExpense",
                Text = "■ Expense",
                Font = new Font("Segoe UI", 8),
                ForeColor = Color.FromArgb(220, 53, 69),
                Location = new Point(505, 4),
                Size = new Size(70, 18),
                AutoSizeMode = LabelAutoSizeMode.None
            });

            root.Controls.Add(_monthlyChartPanel, 0, 2);
        }

        private GridControl CreateGrid(GridView view)
        {
            var grid = new GridControl();
            view.OptionsSelection.MultiSelect = false;
            view.OptionsView.ShowGroupPanel = false;
            grid.MainView = view;
            grid.ViewCollection.Add(view);
            return grid;
        }

        private PanelControl CreateGridPanel(string title, out GridView view, out GridControl grid)
        {
            var panel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
            };

            var titleLabel = new LabelControl
            {
                Text = title,
                Font = new Font("Segoe UI", 11, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = 24,
                Padding = new Padding(4, 2, 4, 0),
                AutoSizeMode = LabelAutoSizeMode.None
            };
            panel.Controls.Add(titleLabel);

            view = new GridView();
            grid = CreateGrid(view);
            grid.Dock = DockStyle.Fill;
            panel.Controls.Add(grid);
            return panel;
        }

        private void BuildMonthlyRow(TableLayoutPanel root)
        {
            root.Controls.Add(CreateGridPanel("Monthly Summary", out _monthlyView, out _monthlyGrid), 0, 3);
        }

        private void BuildBalancesRow(TableLayoutPanel root)
        {
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0, 4, 0, 0)
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            row.Controls.Add(CreateGridPanel("Customer Receivables", out _receivablesView, out _receivablesGrid), 0, 0);
            row.Controls.Add(CreateGridPanel("Supplier Payables", out _payablesView, out _payablesGrid), 1, 0);

            root.Controls.Add(row, 0, 4);
        }

        public async Task LoadAsync()
        {
            await RunAsync(async ct =>
            {
                var from = _fromDateEdit.EditValue is DateTime f ? f.Date : DateTime.Today.AddMonths(-11);
                var to = _toDateEdit.EditValue is DateTime t ? t.Date : DateTime.Today;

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
                var netProfit = revenue - cogs - expenseTotal;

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
                    return new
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
                    .Select(g => new
                    {
                        Customer = customerNames.TryGetValue(g.Key, out var n) ? n : $"Customer #{g.Key}",
                        Balance = g.Sum(o => o.Balance),
                        Transactions = g.Count()
                    })
                    .OrderByDescending(x => x.Balance)
                    .Take(15)
                    .ToList();

                var payableRows = supplierOutstanding
                    .Where(o => o.Balance > 0)
                    .GroupBy(o => o.SupplierId)
                    .Select(g => new
                    {
                        Supplier = supplierNames.TryGetValue(g.Key, out var n) ? n : $"Supplier #{g.Key}",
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
                        BindDashboard(revenue, cogs, expenseTotal, receivables, payables, monthlyRows, receivableRows, payableRows);
                    }));
                    return;
                }

                BindDashboard(revenue, cogs, expenseTotal, receivables, payables, monthlyRows, receivableRows, payableRows);
            });
        }

        private void BindDashboard(decimal revenue, decimal cogs, decimal expenseTotal, decimal receivables, decimal payables,
            System.Collections.IEnumerable monthlyRows, System.Collections.IEnumerable receivableRows, System.Collections.IEnumerable payableRows)
        {
            _revenueValue.Text = revenue.ToString("C2", System.Globalization.CultureInfo.CurrentCulture);
            _cogsValue.Text = cogs.ToString("C2", System.Globalization.CultureInfo.CurrentCulture);
            _expenseValue.Text = expenseTotal.ToString("C2", System.Globalization.CultureInfo.CurrentCulture);

            var net = revenue - cogs - expenseTotal;
            _netProfitValue.Text = net.ToString("C2", System.Globalization.CultureInfo.CurrentCulture);
            _netProfitValue.ForeColor = net >= 0 ? Color.FromArgb(40, 167, 69) : Color.FromArgb(220, 53, 69);

            _receivableValue.Text = receivables.ToString("C2", System.Globalization.CultureInfo.CurrentCulture);
            _payableValue.Text = payables.ToString("C2", System.Globalization.CultureInfo.CurrentCulture);

            DrawMonthlyChart(monthlyRows);

            BindGrid(_monthlyGrid, _monthlyView, monthlyRows);
            BindGrid(_receivablesGrid, _receivablesView, receivableRows);
            BindGrid(_payablesGrid, _payablesView, payableRows);
        }

        private void DrawMonthlyChart(System.Collections.IEnumerable monthlyRows)
        {
            _monthlyChartPanel.SuspendLayout();

            // Keep the three header labels (title + 2 legend), dispose the rest.
            for (int i = _monthlyChartPanel.Controls.Count - 1; i >= 3; i--)
                _monthlyChartPanel.Controls[i].Dispose();

            var rows = monthlyRows.Cast<dynamic>().ToList();
            if (rows.Count == 0)
            {
                _monthlyChartPanel.Controls.Add(new LabelControl
                {
                    Text = "No financial data in the selected range.",
                    Location = new Point(20, 40),
                    AutoSizeMode = LabelAutoSizeMode.None,
                    Size = new Size(400, 20)
                });
                _monthlyChartPanel.ResumeLayout();
                return;
            }

            decimal max = Math.Max(
                rows.Max(r => (decimal)r.Income),
                rows.Max(r => (decimal)r.Expense));
            if (max <= 0m) max = 1m;

            const float chartTop = 30f;
            const float chartHeight = 170f;
            const float groupGap = 14f;
            const float barGap = 3f;
            float chartWidth = _monthlyChartPanel.Width - 24f;
            float groupWidth = Math.Max(10f, (chartWidth / rows.Count) - groupGap);
            float barWidth = Math.Max(3f, (groupWidth - barGap) / 2f);

            for (int i = 0; i < rows.Count; i++)
            {
                decimal income = rows[i].Income;
                decimal expense = rows[i].Expense;
                float x = 12f + (i * (groupWidth + groupGap));

                float incomeHeight = (float)(income / max) * chartHeight;
                var incomeBar = new PanelControl
                {
                    Location = new Point((int)x, (int)(chartTop + (chartHeight - incomeHeight))),
                    Size = new Size((int)barWidth, Math.Max(2, (int)incomeHeight)),
                    BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
                    Appearance = { BackColor = Color.FromArgb(0, 122, 204) }
                };
                _monthlyChartPanel.Controls.Add(incomeBar);

                float expenseHeight = (float)(expense / max) * chartHeight;
                var expenseBar = new PanelControl
                {
                    Location = new Point((int)(x + barWidth + barGap), (int)(chartTop + (chartHeight - expenseHeight))),
                    Size = new Size((int)barWidth, Math.Max(2, (int)expenseHeight)),
                    BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
                    Appearance = { BackColor = Color.FromArgb(220, 53, 69) }
                };
                _monthlyChartPanel.Controls.Add(expenseBar);

                _monthlyChartPanel.Controls.Add(new LabelControl
                {
                    Text = rows[i].Month,
                    Location = new Point((int)x - 6, (int)(chartTop + chartHeight + 4)),
                    Size = new Size((int)groupWidth + 12, 16),
                    AutoSizeMode = LabelAutoSizeMode.None,
                    Appearance = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Center } }
                });
            }

            _monthlyChartPanel.ResumeLayout();
        }

        private void BindGrid(GridControl grid, GridView view, System.Collections.IEnumerable data)
        {
            grid.DataSource = data;
            view.PopulateColumns();

            foreach (GridColumn col in view.Columns)
            {
                if (col.FieldName == "Income" || col.FieldName == "Purchase" || col.FieldName == "Expense" ||
                    col.FieldName == "Net" || col.FieldName == "Balance")
                {
                    col.DisplayFormat.FormatString = "C2";
                    col.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
                }
                col.OptionsColumn.AllowEdit = false;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _ = LoadAsync();
        }
    }
}
