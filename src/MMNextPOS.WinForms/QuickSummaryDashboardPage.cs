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
    /// Quick Summary Dashboard (ucQuickSummaryMain) - KPI tiles and summary grids for daily operations.
    /// Shows today's sales, catalogue health, outstanding balances, recent sales and top products.
    /// </summary>
    public partial class QuickSummaryDashboardPage : AsyncFormBase
    {
        private readonly ISalesService _salesService;
        private readonly IProductService _productService;
        private readonly IOutstandingService _outstandingService;
        private readonly ICustomerService _customerService;
        private readonly ISupplierService _supplierService;

        private SimpleButton _refreshButton = null!;
        private DateEdit _asOfDateEdit = null!;

        // KPI tiles
        private PanelControl _todaySalesCard = null!;
        private LabelControl _todaySalesValue = null!;
        private PanelControl _productCountCard = null!;
        private LabelControl _productCountValue = null!;
        private PanelControl _lowStockCard = null!;
        private LabelControl _lowStockValue = null!;
        private PanelControl _outstandingCard = null!;
        private LabelControl _outstandingValue = null!;
        private PanelControl _customerCountCard = null!;
        private LabelControl _customerCountValue = null!;
        private PanelControl _supplierCountCard = null!;
        private LabelControl _supplierCountValue = null!;

        // Grids
        private GridControl _recentSalesGrid = null!;
        private GridView _recentSalesView = null!;
        private GridControl _topProductsGrid = null!;
        private GridView _topProductsView = null!;
        private GridControl _lowStockGrid = null!;
        private GridView _lowStockView = null!;

        public QuickSummaryDashboardPage(
            ISalesService salesService,
            IProductService productService,
            IOutstandingService outstandingService,
            ICustomerService customerService,
            ISupplierService supplierService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));

            InitializeComponent();
        }

        private void InitializeComponent()
        {
            Text = "Quick Summary Dashboard";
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
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 120));  // KPI tiles
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));    // recent sales / top products
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));    // low stock
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            Controls.Add(root);

            BuildToolbar(root);
            BuildKpiRow(root);
            BuildMiddleRow(root);
            BuildLowStockRow(root);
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
                Text = "Quick Summary Dashboard",
                Font = new Font("Segoe UI", 16, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 122, 204),
                Location = new Point(0, 12),
                Size = new Size(400, 28),
                AutoSizeMode = LabelAutoSizeMode.None
            });

            panel.Controls.Add(new LabelControl
            {
                Text = "As of:",
                Location = new Point(430, 15),
                Size = new Size(40, 22),
                AutoSizeMode = LabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Far } }
            });

            _asOfDateEdit = new DateEdit
            {
                Location = new Point(478, 12),
                Width = 130,
                Properties = { DisplayFormat = { FormatString = "yyyy-MM-dd", FormatType = DevExpress.Utils.FormatType.DateTime } }
            };
            _asOfDateEdit.EditValue = DateTime.Today;
            panel.Controls.Add(_asOfDateEdit);

            _refreshButton = new SimpleButton
            {
                Text = "Refresh",
                Location = new Point(620, 10),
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
                Location = new Point(0, 0),
                Size = new Size(6, 100),
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
                Appearance = { BackColor = accent }
            };
            card.Controls.Add(accentBar);

            card.Controls.Add(new LabelControl
            {
                Text = title,
                Font = new Font("Segoe UI", 10),
                ForeColor = Color.Gray,
                Location = new Point(16, 12),
                Size = new Size(180, 20),
                AutoSizeMode = LabelAutoSizeMode.None
            });

            valueLabel = new LabelControl
            {
                Text = "-",
                Font = new Font("Segoe UI", 20, FontStyle.Bold),
                ForeColor = accent,
                Location = new Point(16, 38),
                Size = new Size(180, 45),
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

            row.Controls.Add(_todaySalesCard = CreateKpiCard("Today's Sales", Color.FromArgb(0, 122, 204), out _todaySalesValue), 0, 0);
            row.Controls.Add(_productCountCard = CreateKpiCard("Products", Color.FromArgb(40, 167, 69), out _productCountValue), 1, 0);
            row.Controls.Add(_lowStockCard = CreateKpiCard("Low Stock", Color.FromArgb(255, 193, 7), out _lowStockValue), 2, 0);
            row.Controls.Add(_outstandingCard = CreateKpiCard("Receivables", Color.FromArgb(220, 53, 69), out _outstandingValue), 3, 0);
            row.Controls.Add(_customerCountCard = CreateKpiCard("Customers", Color.FromArgb(111, 66, 193), out _customerCountValue), 4, 0);
            row.Controls.Add(_supplierCountCard = CreateKpiCard("Suppliers", Color.FromArgb(23, 162, 184), out _supplierCountValue), 5, 0);

            root.Controls.Add(row, 0, 1);
        }

        private GridControl CreateGrid(GridView view)
        {
            var grid = new GridControl { Dock = DockStyle.Fill };
            view.OptionsSelection.MultiSelect = false;
            view.OptionsView.ShowGroupPanel = false;
            grid.MainView = view;
            grid.ViewCollection.Add(view);
            return grid;
        }

        private void BuildMiddleRow(TableLayoutPanel root)
        {
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0, 4, 0, 4)
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Recent sales
            var recentPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
                Padding = new Padding(0, 0, 6, 0)
            };
            recentPanel.Controls.Add(new LabelControl
            {
                Text = "Recent Sales",
                Font = new Font("Segoe UI", 12, FontStyle.Bold),
                Location = new Point(4, 2),
                Size = new Size(300, 22),
                AutoSizeMode = LabelAutoSizeMode.None
            });
            _recentSalesView = new GridView();
            _recentSalesGrid = CreateGrid(_recentSalesView);
            _recentSalesGrid.Location = new Point(4, 28);
            _recentSalesGrid.Size = new Size(recentPanel.Width - 10, recentPanel.Height - 36);
            recentPanel.Controls.Add(_recentSalesGrid);
            _recentSalesGrid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            row.Controls.Add(recentPanel, 0, 0);

            // Top products
            var topPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
                Padding = new Padding(6, 0, 0, 0)
            };
            topPanel.Controls.Add(new LabelControl
            {
                Text = "Top Selling Products",
                Font = new Font("Segoe UI", 12, FontStyle.Bold),
                Location = new Point(10, 2),
                Size = new Size(300, 22),
                AutoSizeMode = LabelAutoSizeMode.None
            });
            _topProductsView = new GridView();
            _topProductsGrid = CreateGrid(_topProductsView);
            _topProductsGrid.Location = new Point(10, 28);
            topPanel.Controls.Add(_topProductsGrid);
            _topProductsGrid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            row.Controls.Add(topPanel, 1, 0);

            root.Controls.Add(row, 0, 2);
        }

        private void BuildLowStockRow(TableLayoutPanel root)
        {
            var panel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
                Padding = new Padding(0, 4, 0, 0)
            };
            panel.Controls.Add(new LabelControl
            {
                Text = "Low Stock Items",
                Font = new Font("Segoe UI", 12, FontStyle.Bold),
                Location = new Point(4, 2),
                Size = new Size(300, 22),
                AutoSizeMode = LabelAutoSizeMode.None
            });
            _lowStockView = new GridView();
            _lowStockGrid = CreateGrid(_lowStockView);
            _lowStockGrid.Location = new Point(4, 28);
            panel.Controls.Add(_lowStockGrid);
            _lowStockGrid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            root.Controls.Add(panel, 0, 3);
        }

        public async Task LoadAsync()
        {
            await RunAsync(async ct =>
            {
                var asOf = _asOfDateEdit.EditValue is DateTime d ? d.Date : DateTime.Today;

                var todaySales = await _salesService.GetAllAsync(asOf, asOf.AddDays(1), null, null, null, ct);
                var todayTotal = todaySales.Sum(s => s.TotalAmount);

                var allProducts = await _productService.GetAllAsync(ct);
                var activeProducts = allProducts.Where(p => p.IsActive && !p.IsDeleted).ToList();
                var lowStock = activeProducts
                    .Where(p => p.MinStockAlertLevel.HasValue && p.StockQuantity < p.MinStockAlertLevel.Value)
                    .OrderBy(p => p.StockQuantity)
                    .ToList();

                var customerOutstanding = await _outstandingService.GetAllCustomerOutstandingAsync(ct);
                var receivables = customerOutstanding.Where(o => o.Balance > 0).Sum(o => o.Balance);

                var customers = await _customerService.GetAllAsync(ct);
                var suppliers = await _supplierService.GetAllAsync(ct);

                var recentSales = (await _salesService.GetAllAsync(null, null, null, null, null, ct))
                    .OrderByDescending(s => s.SaleDate)
                    .Take(20)
                    .Select(s => new
                    {
                        s.Id,
                        InvoiceNo = s.InvoiceNo ?? $"Sale #{s.Id}",
                        s.SaleDate,
                        Status = s.Status ?? "Draft",
                        s.TotalAmount,
                        PaymentMethod = s.PaymentMethod ?? "Cash"
                    })
                    .ToList();

                var topProducts = activeProducts
                    .OrderByDescending(p => p.StockQuantity * p.Price)
                    .Take(10)
                    .Select(p => new
                    {
                        p.Name,
                        p.Sku,
                        p.StockQuantity,
                        p.Price,
                        Value = p.StockQuantity * p.Price
                    })
                    .ToList();

                var lowStockRows = lowStock
                    .Select(p => new
                    {
                        p.Name,
                        p.Sku,
                        p.StockQuantity,
                        MinLevel = p.MinStockAlertLevel ?? 0,
                        Shortfall = (p.MinStockAlertLevel ?? 0) - p.StockQuantity
                    })
                    .ToList();

                if (InvokeRequired)
                {
                    BeginInvoke(new Action(() =>
                    {
                        BindDashboard(todayTotal, activeProducts.Count, lowStock.Count, receivables,
                            customers.Count, suppliers.Count, recentSales, topProducts, lowStockRows);
                    }));
                    return;
                }

                BindDashboard(todayTotal, activeProducts.Count, lowStock.Count, receivables,
                    customers.Count, suppliers.Count, recentSales, topProducts, lowStockRows);
            });
        }

        private void BindDashboard(decimal todayTotal, int productCount, int lowStockCount, decimal receivables,
            int customerCount, int supplierCount,
            System.Collections.IEnumerable recentSales, System.Collections.IEnumerable topProducts,
            System.Collections.IEnumerable lowStockRows)
        {
            _todaySalesValue.Text = $"K {todayTotal:N2}";
            _productCountValue.Text = productCount.ToString("N0");
            _lowStockValue.Text = lowStockCount.ToString("N0");
            _outstandingValue.Text = $"K {receivables:N2}";
            _customerCountValue.Text = customerCount.ToString("N0");
            _supplierCountValue.Text = supplierCount.ToString("N0");

            _lowStockValue.ForeColor = lowStockCount > 0 ? Color.FromArgb(255, 193, 7) : Color.FromArgb(40, 167, 69);
            _outstandingValue.ForeColor = receivables > 0 ? Color.FromArgb(220, 53, 69) : Color.FromArgb(40, 167, 69);

            BindGrid(_recentSalesGrid, _recentSalesView, recentSales);
            BindGrid(_topProductsGrid, _topProductsView, topProducts);
            BindGrid(_lowStockGrid, _lowStockView, lowStockRows);
        }

        private void BindGrid(GridControl grid, GridView view, System.Collections.IEnumerable data)
        {
            grid.DataSource = data;
            view.PopulateColumns();

            foreach (GridColumn col in view.Columns)
            {
                if (col.FieldName.EndsWith("Amount") || col.FieldName == "Price" || col.FieldName == "Value")
                {
                    col.DisplayFormat.FormatString = "N2";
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
