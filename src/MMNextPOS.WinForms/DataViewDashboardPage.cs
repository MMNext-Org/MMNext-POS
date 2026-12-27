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

        private NativeButton _refreshButton = null!;
        private NativeDateEdit _fromDateEdit = null!;
        private NativeDateEdit _toDateEdit = null!;

        private NativeLabel _salesTotalValue = null!;
        private NativeLabel _purchaseTotalValue = null!;
        private NativeLabel _expenseTotalValue = null!;
        private NativeLabel _netPositionValue = null!;
        private NativeLabel _customerCountValue = null!;
        private NativeLabel _supplierCountValue = null!;

        // Bar chart host (sales by day)
        private CardPanel _salesChartPanel = null!;

        // Grids
        private DataGridView _salesByMethodGrid = null!;
        private DataGridView _topProductsGrid = null!;
        private DataGridView _topCustomersGrid = null!;
        private DataGridView _topSuppliersGrid = null!;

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
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // toolbar (wraps)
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
            var panel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = true,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = BrandTheme.Cream,
                Padding = new Padding(0, 4, 0, 4)
            };

            panel.Controls.Add(new NativeLabel
            {
                Text = "Data View Dashboard",
                Font = new Font(BrandTheme.FontFamily, 16, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                Size = new Size(340, 48),
                Margin = new Padding(0, 2, 12, 2),
                AutoSizeMode = NativeLabelAutoSizeMode.None
            });

            panel.Controls.Add(new NativeLabel
            {
                Text = "From:",
                Size = new Size(52, 48),
                Margin = new Padding(8, 2, 2, 2),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } }
            });
            _fromDateEdit = new NativeDateEdit
            {
                Width = 150,
                Height = 48,
                Margin = new Padding(2, 2, 8, 2),
                Properties = { DisplayFormat = { FormatString = "yyyy-MM-dd", FormatType = NativeFormatType.DateTime } }
            };
            _fromDateEdit.EditValue = DateTime.Today.AddDays(-30);
            BrandTheme.StyleInput(_fromDateEdit);
            panel.Controls.Add(_fromDateEdit);

            panel.Controls.Add(new NativeLabel
            {
                Text = "To:",
                Size = new Size(36, 48),
                Margin = new Padding(8, 2, 2, 2),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } }
            });
            _toDateEdit = new NativeDateEdit
            {
                Width = 150,
                Height = 48,
                Margin = new Padding(2, 2, 8, 2),
                Properties = { DisplayFormat = { FormatString = "yyyy-MM-dd", FormatType = NativeFormatType.DateTime } }
            };
            _toDateEdit.EditValue = DateTime.Today;
            BrandTheme.StyleInput(_toDateEdit);
            panel.Controls.Add(_toDateEdit);

            _refreshButton = new NativeButton
            {
                Text = "Refresh",
                Size = new Size(140, 48),
                Margin = new Padding(8, 2, 2, 2)
            };
            BrandTheme.StylePrimaryButton(_refreshButton);
            _refreshButton.Click += async (s, e) => await LoadAsync();
            panel.Controls.Add(_refreshButton);

            root.Controls.Add(panel, 0, 0);
        }

        private CardPanel CreateKpiCard(string title, Color accent, out NativeLabel valueLabel) =>
            BrandTheme.CreateKpiCard(title, accent, out valueLabel);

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

            row.Controls.Add(CreateKpiCard("Sales Total", BrandTheme.Primary, out _salesTotalValue), 0, 0);
            row.Controls.Add(CreateKpiCard("Purchases", BrandTheme.Blend(BrandTheme.Primary, BrandTheme.Accent, 0.45), out _purchaseTotalValue), 1, 0);
            row.Controls.Add(CreateKpiCard("Expenses", BrandTheme.Warning, out _expenseTotalValue), 2, 0);
            row.Controls.Add(CreateKpiCard("Net Position", BrandTheme.Primary, out _netPositionValue), 3, 0);
            row.Controls.Add(CreateKpiCard("Customers", BrandTheme.Blend(BrandTheme.Accent, BrandTheme.Primary, 0.35), out _customerCountValue), 4, 0);
            row.Controls.Add(CreateKpiCard("Suppliers", BrandTheme.Blend(BrandTheme.Warning, BrandTheme.Danger, 0.35), out _supplierCountValue), 5, 0);

            root.Controls.Add(row, 0, 1);
        }

        private void BuildChartRow(TableLayoutPanel root)
        {
            _salesChartPanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 4, 6, 4),
                Padding = new Padding(0, 4, 0, 4)
            };
            _salesChartPanel.Controls.Add(new NativeLabel
            {
                Text = "Sales by Day",
                Font = new Font(BrandTheme.FontFamily, 12, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                Location = new Point(4, 2),
                Size = new Size(300, 22),
                AutoSizeMode = NativeLabelAutoSizeMode.None
            });

            root.Controls.Add(_salesChartPanel, 0, 2);
        }

        private static DataGridView CreateGrid() => NativeGridHelper.CreateListGrid();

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

            row.Controls.Add(CreateGridPanel("Sales by Payment Method", out _salesByMethodGrid), 0, 0);
            row.Controls.Add(CreateGridPanel("Top Selling Products", out _topProductsGrid), 1, 0);
            row.Controls.Add(CreateGridPanel("Top Customers", out _topCustomersGrid), 0, 1);
            row.Controls.Add(CreateGridPanel("Top Suppliers", out _topSuppliersGrid), 1, 1);

            root.Controls.Add(row, 0, 3);
        }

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
                Font = new Font(BrandTheme.FontFamily, 11, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                Dock = DockStyle.Top,
                Height = 24,
                Padding = new Padding(4, 2, 4, 0),
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            panel.Controls.Add(titleLabel);

            grid = CreateGrid();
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
            _netPositionValue.ForeColor = net >= 0 ? BrandTheme.PrimaryText : BrandTheme.DangerText;

            _customerCountValue.Text = customerCount.ToString("N0");
            _supplierCountValue.Text = supplierCount.ToString("N0");

            DrawSalesChart(byDay);

            BindGrid(_salesByMethodGrid, byMethod);
            BindGrid(_topProductsGrid, topProducts);
            BindGrid(_topCustomersGrid, topCustomers);
            BindGrid(_topSuppliersGrid, topSuppliers);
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
                _salesChartPanel.Controls.Add(new NativeLabel
                {
                    Text = "No sales data in the selected range.",
                    ForeColor = BrandTheme.MutedText,
                    Location = new Point(20, 40),
                    AutoSizeMode = NativeLabelAutoSizeMode.None,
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

                var bar = new NativePanel
                {
                    Location = new Point((int)x, (int)(chartTop + (chartHeight - barHeight))),
                    Size = new Size((int)barWidth, Math.Max(2, (int)barHeight)),
                    BorderStyle = BorderStyle.None,
                    Appearance = { BackColor = BrandTheme.Primary }
                };
                _salesChartPanel.Controls.Add(bar);

                _salesChartPanel.Controls.Add(new NativeLabel
                {
                    Text = rows[i].Date.ToString("MM-dd"),
                    Location = new Point((int)x - 4, (int)(chartTop + chartHeight + 4)),
                    Size = new Size((int)barWidth + 8, 16),
                    AutoSizeMode = NativeLabelAutoSizeMode.None,
                    Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Center } }
                });
            }

            _salesChartPanel.ResumeLayout();
        }

        private static void BindGrid(DataGridView grid, System.Collections.IEnumerable data)
        {
            // Was DevExpress PopulateColumns().
            NativeGridHelper.BindAutoColumns(grid, data, "Total", "Value", "Price");
        }

        private bool _loadInFlight;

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
    }
}
