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
    /// Data View Dashboard (ucDataView) - analytical views of sales, purchases, stock and customers
    /// with in-form bar visualisations and detail grids.
    /// </summary>
    public partial class DataViewDashboardPage : AsyncFormBase
    {
        private readonly ISalesService _salesService;
        private readonly IPurchaseService _purchaseService;
        private readonly IExpenseService _expenseService;
        private readonly IProductService _productService;
        private readonly ICustomerService _customerService;
        private readonly ISupplierService _supplierService;

        private SimpleButton _refreshButton = null!;
        private DateEdit _fromDateEdit = null!;
        private DateEdit _toDateEdit = null!;

        private LabelControl _salesTotalValue = null!;
        private LabelControl _purchaseTotalValue = null!;
        private LabelControl _expenseTotalValue = null!;
        private LabelControl _netPositionValue = null!;
        private LabelControl _customerCountValue = null!;
        private LabelControl _supplierCountValue = null!;

        // Bar chart host (sales by day)
        private PanelControl _salesChartPanel = null!;

        // Grids
        private GridControl _salesByMethodGrid = null!;
        private GridView _salesByMethodView = null!;
        private GridControl _topProductsGrid = null!;
        private GridView _topProductsView = null!;
        private GridControl _topCustomersGrid = null!;
        private GridView _topCustomersView = null!;
        private GridControl _topSuppliersGrid = null!;
        private GridView _topSuppliersView = null!;

        public DataViewDashboardPage(
            ISalesService salesService,
            IPurchaseService purchaseService,
            IExpenseService expenseService,
            IProductService productService,
            ICustomerService customerService,
            ISupplierService supplierService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _expenseService = expenseService ?? throw new ArgumentNullException(nameof(expenseService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));

            InitializeComponent();
        }

        private void InitializeComponent()
        {
            Text = "Data View Dashboard";
            Size = new Size(1280, 860);
            MinimumSize = new Size(1000, 700);
            StartPosition = FormStartPosition.CenterParent;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(12)
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));   // toolbar
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // KPI tiles (auto-height)
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 40));    // sales chart
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 60));    // detail grids
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            Controls.Add(root);

            BuildToolbar(root);
            BuildKpiRow(root);
            BuildChartRow(root);
            BuildDetailRow(root);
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
                Text = "Data View Dashboard",
                Font = new Font("Segoe UI", 16, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 122, 204),
                Location = new Point(0, 12),
                Size = new Size(400, 28),
                AutoSizeMode = LabelAutoSizeMode.None
            });

            panel.Controls.Add(new LabelControl
            {
                Text = "From:",
                Location = new Point(415, 15),
                Size = new Size(38, 22),
                AutoSizeMode = LabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Far } }
            });
            _fromDateEdit = new DateEdit
            {
                Location = new Point(458, 12),
                Width = 130,
                Properties = { DisplayFormat = { FormatString = "yyyy-MM-dd", FormatType = DevExpress.Utils.FormatType.DateTime } }
            };
            _fromDateEdit.EditValue = DateTime.Today.AddDays(-30);
            panel.Controls.Add(_fromDateEdit);

            panel.Controls.Add(new LabelControl
            {
                Text = "To:",
                Location = new Point(595, 15),
                Size = new Size(28, 22),
                AutoSizeMode = LabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Far } }
            });
            _toDateEdit = new DateEdit
            {
                Location = new Point(628, 12),
                Width = 130,
                Properties = { DisplayFormat = { FormatString = "yyyy-MM-dd", FormatType = DevExpress.Utils.FormatType.DateTime } }
            };
            _toDateEdit.EditValue = DateTime.Today;
            panel.Controls.Add(_toDateEdit);

            _refreshButton = new SimpleButton
            {
                Text = "Refresh",
                Location = new Point(770, 10),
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

            row.Controls.Add(CreateKpiCard("Sales Total", Color.FromArgb(0, 122, 204), out _salesTotalValue), 0, 0);
            row.Controls.Add(CreateKpiCard("Purchases", Color.FromArgb(111, 66, 193), out _purchaseTotalValue), 1, 0);
            row.Controls.Add(CreateKpiCard("Expenses", Color.FromArgb(255, 138, 101), out _expenseTotalValue), 2, 0);
            row.Controls.Add(CreateKpiCard("Net Position", Color.FromArgb(40, 167, 69), out _netPositionValue), 3, 0);
            row.Controls.Add(CreateKpiCard("Customers", Color.FromArgb(23, 162, 184), out _customerCountValue), 4, 0);
            row.Controls.Add(CreateKpiCard("Suppliers", Color.FromArgb(253, 126, 20), out _supplierCountValue), 5, 0);

            root.Controls.Add(row, 0, 1);
        }

        private void BuildChartRow(TableLayoutPanel root)
        {
            _salesChartPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
                Padding = new Padding(0, 4, 0, 4)
            };
            _salesChartPanel.Controls.Add(new LabelControl
            {
                Text = "Sales by Day",
                Font = new Font("Segoe UI", 12, FontStyle.Bold),
                Location = new Point(4, 2),
                Size = new Size(300, 22),
                AutoSizeMode = LabelAutoSizeMode.None
            });

            root.Controls.Add(_salesChartPanel, 0, 2);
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

        private void BuildDetailRow(TableLayoutPanel root)
        {
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 2,
                Padding = new Padding(0, 4, 0, 0)
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

            row.Controls.Add(CreateGridPanel("Sales by Payment Method", out _salesByMethodView, out _salesByMethodGrid), 0, 0);
            row.Controls.Add(CreateGridPanel("Top Selling Products", out _topProductsView, out _topProductsGrid), 1, 0);
            row.Controls.Add(CreateGridPanel("Top Customers", out _topCustomersView, out _topCustomersGrid), 0, 1);
            row.Controls.Add(CreateGridPanel("Top Suppliers", out _topSuppliersView, out _topSuppliersGrid), 1, 1);

            root.Controls.Add(row, 0, 3);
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

        public async Task LoadAsync()
        {
            await RunAsync(async ct =>
            {
                var from = _fromDateEdit.EditValue is DateTime f ? f.Date : DateTime.Today.AddDays(-30);
                var to = _toDateEdit.EditValue is DateTime t ? t.Date : DateTime.Today;

                var sales = await _salesService.GetAllAsync(from, to.AddDays(1), null, null, null, ct);
                var salesList = sales.ToList();

                var purchases = await _purchaseService.GetAllAsync(ct);
                var purchasesList = purchases
                    .Where(p => p.PurchaseDate >= from && p.PurchaseDate < to.AddDays(1))
                    .ToList();

                var expenses = await _expenseService.GetAllAsync(ct);
                var expensesList = expenses
                    .Where(e => e.ExpenseDate >= from && e.ExpenseDate < to.AddDays(1))
                    .ToList();

                var salesTotal = salesList.Sum(s => s.TotalAmount);
                var purchaseTotal = purchasesList.Sum(p => p.TotalAmount);
                var expenseTotal = expensesList.Sum(e => e.Amount);

                var customers = await _customerService.GetAllAsync(ct);
                var suppliers = await _supplierService.GetAllAsync(ct);
                var allProducts = await _productService.GetAllAsync(ct);

                var byMethod = salesList
                    .GroupBy(s => s.PaymentMethod ?? "Cash")
                    .Select(g => new { Method = g.Key, Count = g.Count(), Total = g.Sum(s => s.TotalAmount) })
                    .OrderByDescending(x => x.Total)
                    .ToList();

                var topCust = salesList
                    .GroupBy(s => s.CustomerId)
                    .Select(g => new { g.Key, Total = g.Sum(s => s.TotalAmount), Count = g.Count() })
                    .OrderByDescending(x => x.Total)
                    .Take(10)
                    .ToList();
                var customerNames = new Dictionary<int, string>();
                foreach (var c in customers)
                    customerNames[c.Id] = c.Name;
                var topCustomers = topCust
                    .Select(x => new { Customer = customerNames.TryGetValue(x.Key, out var n) ? n : $"Customer #{x.Key}", x.Count, x.Total })
                    .ToList();

                var topSupp = purchasesList
                    .GroupBy(p => p.SupplierId)
                    .Select(g => new { g.Key, Total = g.Sum(p => p.TotalAmount), Count = g.Count() })
                    .OrderByDescending(x => x.Total)
                    .Take(10)
                    .ToList();
                var supplierNames = new Dictionary<int, string>();
                foreach (var s in suppliers)
                    supplierNames[s.Id] = s.Name;
                var topSupplierRows = topSupp
                    .Select(x => new { Supplier = supplierNames.TryGetValue(x.Key, out var n) ? n : $"Supplier #{x.Key}", x.Count, x.Total })
                    .ToList();

                var topProductRows = allProducts
                    .Where(p => p.IsActive && !p.IsDeleted)
                    .OrderByDescending(p => p.StockQuantity * p.Price)
                    .Take(10)
                    .Select(p => new { p.Name, p.Sku, p.StockQuantity, p.Price, Value = p.StockQuantity * p.Price })
                    .ToList();

                var byDay = salesList
                    .GroupBy(s => s.SaleDate.Date)
                    .Select(g => new { Date = g.Key, Total = g.Sum(s => s.TotalAmount) })
                    .OrderBy(x => x.Date)
                    .ToList();

                if (InvokeRequired)
                {
                    BeginInvoke(new Action(() =>
                    {
                        BindDashboard(salesTotal, purchaseTotal, expenseTotal, customers.Count, suppliers.Count,
                            byDay, byMethod, topProductRows, topCustomers, topSupplierRows);
                    }));
                    return;
                }

                BindDashboard(salesTotal, purchaseTotal, expenseTotal, customers.Count, suppliers.Count,
                    byDay, byMethod, topProductRows, topCustomers, topSupplierRows);
            });
        }

        private void BindDashboard(decimal salesTotal, decimal purchaseTotal, decimal expenseTotal,
            int customerCount, int supplierCount,
            System.Collections.IEnumerable byDay, System.Collections.IEnumerable byMethod,
            System.Collections.IEnumerable topProducts, System.Collections.IEnumerable topCustomers,
            System.Collections.IEnumerable topSuppliers)
        {
            _salesTotalValue.Text = salesTotal.ToString("C2", System.Globalization.CultureInfo.CurrentCulture);
            _purchaseTotalValue.Text = purchaseTotal.ToString("C2", System.Globalization.CultureInfo.CurrentCulture);
            _expenseTotalValue.Text = expenseTotal.ToString("C2", System.Globalization.CultureInfo.CurrentCulture);

            var net = salesTotal - purchaseTotal - expenseTotal;
            _netPositionValue.Text = net.ToString("C2", System.Globalization.CultureInfo.CurrentCulture);
            _netPositionValue.ForeColor = net >= 0 ? Color.FromArgb(40, 167, 69) : Color.FromArgb(220, 53, 69);

            _customerCountValue.Text = customerCount.ToString("N0");
            _supplierCountValue.Text = supplierCount.ToString("N0");

            DrawSalesChart(byDay);

            BindGrid(_salesByMethodGrid, _salesByMethodView, byMethod);
            BindGrid(_topProductsGrid, _topProductsView, topProducts);
            BindGrid(_topCustomersGrid, _topCustomersView, topCustomers);
            BindGrid(_topSuppliersGrid, _topSuppliersView, topSuppliers);
        }

        private void DrawSalesChart(System.Collections.IEnumerable byDay)
        {
            _salesChartPanel.SuspendLayout();

            // Remove previously drawn bars (keep the title label at index 0)
            for (int i = _salesChartPanel.Controls.Count - 1; i >= 1; i--)
                _salesChartPanel.Controls[i].Dispose();

            var rows = byDay.Cast<dynamic>().ToList();
            if (rows.Count == 0)
            {
                _salesChartPanel.Controls.Add(new LabelControl
                {
                    Text = "No sales data in the selected range.",
                    Location = new Point(20, 40),
                    AutoSizeMode = LabelAutoSizeMode.None,
                    Size = new Size(400, 20)
                });
                _salesChartPanel.ResumeLayout();
                return;
            }

            decimal max = rows.Max(r => (decimal)r.Total);
            if (max <= 0m) max = 1m;

            const float chartTop = 30f;
            const float chartHeight = 170f;
            const float barGap = 6f;
            float chartWidth = _salesChartPanel.Width - 24f;
            float barWidth = Math.Max(6f, (chartWidth / rows.Count) - barGap);

            for (int i = 0; i < rows.Count; i++)
            {
                decimal total = rows[i].Total;
                float barHeight = (float)(total / max) * chartHeight;
                float x = 12f + (i * (barWidth + barGap));

                var bar = new PanelControl
                {
                    Location = new Point((int)x, (int)(chartTop + (chartHeight - barHeight))),
                    Size = new Size((int)barWidth, Math.Max(2, (int)barHeight)),
                    BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
                    Appearance = { BackColor = Color.FromArgb(0, 122, 204) }
                };
                _salesChartPanel.Controls.Add(bar);

                _salesChartPanel.Controls.Add(new LabelControl
                {
                    Text = rows[i].Date.ToString("MM-dd"),
                    Location = new Point((int)x - 4, (int)(chartTop + chartHeight + 4)),
                    Size = new Size((int)barWidth + 8, 16),
                    AutoSizeMode = LabelAutoSizeMode.None,
                    Appearance = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Center } }
                });
            }

            _salesChartPanel.ResumeLayout();
        }

        private void BindGrid(GridControl grid, GridView view, System.Collections.IEnumerable data)
        {
            grid.DataSource = data;
            view.PopulateColumns();

            foreach (GridColumn col in view.Columns)
            {
                if (col.FieldName == "Total" || col.FieldName == "Value" || col.FieldName == "Price")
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
