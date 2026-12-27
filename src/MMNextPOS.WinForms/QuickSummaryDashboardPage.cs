using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Quick Summary Dashboard — commercial POS daily overview.
    /// Primary KPI cards (today's sales, today's invoices, low stock,
    /// receivables), a compact catalogue strip (products / customers /
    /// suppliers), recent sales, top products by stock value and the
    /// low-stock watch list. Every figure comes from the live services;
    /// nothing is estimated or hard-coded. All colours come from
    /// <see cref="BrandTheme"/> so the 5 themes keep working, and every
    /// caption is an English dictionary key that
    /// <see cref="FormLocalizer"/> translates to Myanmar.
    /// </summary>
    public partial class QuickSummaryDashboardPage : AsyncFormBase
    {
        private readonly ISalesService _salesService;
        private readonly IProductService _productService;
        private readonly IOutstandingService _outstandingService;
        private readonly ICustomerService _customerService;
        private readonly ISupplierService _supplierService;

        private NativeButton _refreshButton = null!;
        private NativeDateEdit _asOfDateEdit = null!;
        private NativeLabel _lastUpdatedLabel = null!;

        // Primary KPI values
        private NativeLabel _todaySalesValue = null!;
        private NativeLabel _todayInvoicesValue = null!;
        private NativeLabel _lowStockValue = null!;
        private NativeLabel _outstandingValue = null!;
        private NativeLabel _todaySalesTrend = null!;
        private NativeLabel _todayInvoicesTrend = null!;
        private NativeLabel _lowStockTrend = null!;
        private NativeLabel _outstandingTrend = null!;
        private CardPanel _todaySalesCard = null!;

        // Catalogue strip values
        private NativeLabel _productCountValue = null!;
        private NativeLabel _customerCountValue = null!;
        private NativeLabel _supplierCountValue = null!;

        // Section grids, count badges and empty-state hints
        private DataGridView _recentSalesGrid = null!;
        private DataGridView _topProductsGrid = null!;
        private DataGridView _lowStockGrid = null!;
        private NativeLabel _recentSalesCount = null!;
        private NativeLabel _topProductsCount = null!;
        private NativeLabel _lowStockCount = null!;
        private NativeLabel _recentSalesEmpty = null!;
        private NativeLabel _topProductsEmpty = null!;
        private NativeLabel _lowStockEmpty = null!;

        private DateTime? _lastUpdated;
        private bool _loadInFlight;

        private sealed record RecentSaleRow(
            int Id, string InvoiceNo, DateTime SaleDate, string Status,
            decimal TotalAmount, string PaymentMethod);

        private sealed record TopProductRow(
            string Name, string Sku, int StockQuantity, decimal Price, decimal Value);

        private sealed record LowStockRow(
            string Name, string Sku, int StockQuantity, int MinLevel, int Shortfall);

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
            FormLocalizer.LanguageChanged += UpdateLastUpdatedLabel;
        }

        private void InitializeComponent()
        {
            Text = "Quick Summary Dashboard";
            Size = new Size(1280, 880);
            MinimumSize = new Size(1000, 720);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = BrandTheme.Cream;
            ForeColor = BrandTheme.Text;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(12, 8, 12, 12),
                BackColor = BrandTheme.Cream
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));   // header / toolbar
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 154));  // primary KPI cards
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));  // catalogue strip
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 54));    // recent sales / top products
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 46));    // low stock
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            Controls.Add(root);

            BuildHeader(root);
            BuildKpiRow(root);
            BuildCatalogueStrip(root);
            BuildMiddleRow(root);
            BuildLowStockRow(root);
        }

        private void BuildHeader(TableLayoutPanel root)
        {
            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(6, 2, 6, 4),
                BackColor = BrandTheme.Cream
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var titles = new Panel { Dock = DockStyle.Fill, BackColor = BrandTheme.Cream };
            titles.Controls.Add(new NativeLabel
            {
                Text = "Quick Summary Dashboard",
                Font = BrandTheme.TitleFont,
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Cream,
                Dock = DockStyle.Top,
                Height = 36,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            });
            _lastUpdatedLabel = new NativeLabel
            {
                Text = "Daily Overview",
                Font = new Font(BrandTheme.FontFamily, 10.5F),
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Cream,
                Dock = DockStyle.Top,
                Height = 26,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            titles.Controls.Add(_lastUpdatedLabel);
            header.Controls.Add(titles, 0, 0);

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(0, 12, 0, 0),
                BackColor = BrandTheme.Cream
            };
            actions.Controls.Add(new NativeLabel
            {
                Text = "As of:",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(56, CommercialListUi.TouchHeight),
                Font = new Font(BrandTheme.FontFamily, 10.5F, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Cream,
                TextAlign = ContentAlignment.MiddleRight,
                Margin = new Padding(8, 2, 2, 2)
            });

            _asOfDateEdit = new NativeDateEdit
            {
                Width = 168,
                Height = CommercialListUi.TouchHeight,
                Margin = new Padding(2, 2, 10, 2),
                Font = new Font(BrandTheme.FontFamily, 11F),
                Properties = { DisplayFormat = { FormatString = "yyyy-MM-dd", FormatType = NativeFormatType.DateTime } }
            };
            _asOfDateEdit.EditValue = DateTime.Today;
            BrandTheme.StyleInput(_asOfDateEdit);
            _asOfDateEdit.EditValueChanged += (s, e) => _ = LoadGuardedAsync();
            actions.Controls.Add(_asOfDateEdit);

            _refreshButton = new NativeButton
            {
                Text = "↻ Refresh",
                Width = 168,
                Height = 52,
                Margin = new Padding(2, 0, 2, 2),
                ToolTip = "Refresh"
            };
            BrandTheme.StylePrimaryButton(_refreshButton);
            _refreshButton.Click += async (s, e) => await LoadGuardedAsync();
            actions.Controls.Add(_refreshButton);

            header.Controls.Add(actions, 1, 0);
            root.Controls.Add(header, 0, 0);
        }

        private void BuildKpiRow(TableLayoutPanel root)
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

            _todaySalesCard = BrandTheme.CreateKpiCard(
                "Today's Sales", BrandTheme.Primary, out _todaySalesValue, out _todaySalesTrend,
                showSparkline: true);
            row.Controls.Add(_todaySalesCard, 0, 0);
            row.Controls.Add(BrandTheme.CreateKpiCard(
                "Today's Invoices", BrandTheme.Accent, out _todayInvoicesValue, out _todayInvoicesTrend), 1, 0);
            row.Controls.Add(BrandTheme.CreateKpiCard(
                "Low Stock", BrandTheme.Warning, out _lowStockValue, out _lowStockTrend), 2, 0);
            row.Controls.Add(BrandTheme.CreateKpiCard(
                "Receivables", BrandTheme.Danger, out _outstandingValue, out _outstandingTrend), 3, 0);

            root.Controls.Add(row, 0, 1);
        }

        private void BuildCatalogueStrip(TableLayoutPanel root)
        {
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Padding = new Padding(0, 2, 0, 2),
                BackColor = BrandTheme.Cream
            };
            for (var i = 0; i < 3; i++)
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            row.Controls.Add(CreateCompactKpiCard("Products",
                BrandTheme.Blend(BrandTheme.Primary, BrandTheme.Accent, 0.45), out _productCountValue), 0, 0);
            row.Controls.Add(CreateCompactKpiCard("Customers",
                BrandTheme.Blend(BrandTheme.Accent, BrandTheme.Primary, 0.35), out _customerCountValue), 1, 0);
            row.Controls.Add(CreateCompactKpiCard("Suppliers",
                BrandTheme.Blend(BrandTheme.Primary, BrandTheme.Warning, 0.35), out _supplierCountValue), 2, 0);

            root.Controls.Add(row, 0, 2);
        }

        private static CardPanel CreateKpiCard(string title, Color accent, out NativeLabel valueLabel)
        {
            var card = BrandTheme.CreateKpiCard(title, accent, out valueLabel);
            valueLabel.Text = "—";
            return card;
        }

        private static CardPanel CreateCompactKpiCard(string title, Color accent, out NativeLabel valueLabel)
        {
            var card = CreateKpiCard(title, accent, out valueLabel);
            valueLabel.Font = new Font(BrandTheme.FontFamily, 18F, FontStyle.Bold);
            return card;
        }

        /// <summary>
        /// Section card: bold title, live row-count badge on the right,
        /// the grid, and an empty-state hint shown only when there are
        /// no rows.
        /// </summary>
        private CardPanel CreateSectionCard(
            string title, Color accent, out NativeLabel countBadge, out NativeLabel emptyHint)
        {
            var panel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 4, 6, 4),
                Padding = new Padding(14, 10, 14, 12)
            };

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 40,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = BrandTheme.Surface,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            header.Controls.Add(new NativeLabel
            {
                Text = title,
                Font = new Font(BrandTheme.FontFamily, 12.5F, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                Padding = new Padding(4, 2, 4, 0),
                AutoSizeMode = NativeLabelAutoSizeMode.None
            }, 0, 0);

            countBadge = new NativeLabel
            {
                Text = "0",
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Blend(accent, BrandTheme.Surface, 0.78),
                Size = new Size(64, 32),
                Margin = new Padding(4, 4, 4, 4),
                TextAlign = ContentAlignment.MiddleCenter,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            header.Controls.Add(countBadge, 1, 0);
            panel.Controls.Add(header);

            emptyHint = new NativeLabel
            {
                Text = "No data",
                Font = new Font(BrandTheme.FontFamily, 10.5F, FontStyle.Italic),
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Bottom,
                Height = 30,
                TextAlign = ContentAlignment.MiddleCenter,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Visible = false
            };
            panel.Controls.Add(emptyHint);

            return panel;
        }

        private void BuildMiddleRow(TableLayoutPanel root)
        {
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0, 2, 0, 2),
                BackColor = BrandTheme.Cream
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var recentPanel = CreateSectionCard(
                "Recent Sales", BrandTheme.Primary, out _recentSalesCount, out _recentSalesEmpty);
            _recentSalesGrid = NativeGridHelper.CreateListGrid();
            _recentSalesGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("InvoiceNo", "Invoice No", 140),
                DateColumn("SaleDate", "Date", 150),
                CommercialListUi.TextColumn("Status", "Status", 120),
                CommercialListUi.MoneyColumn("TotalAmount", "Total Amount", 130),
                CommercialListUi.TextColumn("PaymentMethod", "Payment Method", 130)
            });
            _recentSalesGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _recentSalesGrid.CellFormatting += RecentSalesGrid_CellFormatting;
            recentPanel.Controls.Add(_recentSalesGrid);
            row.Controls.Add(recentPanel, 0, 0);

            // Ordered by stock value (quantity x price) — the caption
            // says so instead of claiming these are the best sellers.
            var topPanel = CreateSectionCard(
                "Top Products by Stock Value", BrandTheme.Accent, out _topProductsCount, out _topProductsEmpty);
            _topProductsGrid = NativeGridHelper.CreateListGrid();
            _topProductsGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("Name", "Name", 220),
                CommercialListUi.TextColumn("Sku", "SKU", 110),
                CenterColumn("StockQuantity", "Stock", 90),
                CommercialListUi.MoneyColumn("Price", "Price", 110),
                CommercialListUi.MoneyColumn("Value", "Stock Value", 130)
            });
            _topProductsGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            topPanel.Controls.Add(_topProductsGrid);
            row.Controls.Add(topPanel, 1, 0);

            root.Controls.Add(row, 0, 3);
        }

        private void BuildLowStockRow(TableLayoutPanel root)
        {
            var panel = CreateSectionCard(
                "Low Stock Items", BrandTheme.Warning, out _lowStockCount, out _lowStockEmpty);
            _lowStockGrid = NativeGridHelper.CreateListGrid();
            _lowStockGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("Name", "Name", 320),
                CommercialListUi.TextColumn("Sku", "SKU", 160),
                CenterColumn("StockQuantity", "Stock", 120),
                CenterColumn("MinLevel", "Min Level", 120),
                CenterColumn("Shortfall", "Shortfall", 120)
            });
            _lowStockGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _lowStockGrid.CellFormatting += LowStockGrid_CellFormatting;
            panel.Controls.Add(_lowStockGrid);

            root.Controls.Add(panel, 0, 4);
        }

        private static DataGridViewTextBoxColumn DateColumn(string property, string header, int width) =>
            new()
            {
                DataPropertyName = property,
                HeaderText = header,
                Width = width,
                DefaultCellStyle = { Format = "yyyy-MM-dd HH:mm" }
            };

        private static DataGridViewTextBoxColumn CenterColumn(string property, string header, int width) =>
            new()
            {
                DataPropertyName = property,
                HeaderText = header,
                Width = width,
                DefaultCellStyle =
                {
                    Format = "#,##0",
                    Alignment = DataGridViewContentAlignment.MiddleCenter
                }
            };

        private void RecentSalesGrid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _recentSalesGrid.Rows[e.RowIndex].DataBoundItem is not RecentSaleRow sale)
                return;
            switch (_recentSalesGrid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "InvoiceNo":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(sale.Status);
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, sale.Status);
                    break;
            }
        }

        private void LowStockGrid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _lowStockGrid.Rows[e.RowIndex].DataBoundItem is not LowStockRow item)
                return;
            switch (_lowStockGrid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "StockQuantity":
                    CommercialListUi.Badge(e.CellStyle,
                        item.StockQuantity <= 0 ? BrandTheme.Danger : BrandTheme.Warning,
                        item.StockQuantity <= 0 ? BrandTheme.Danger : BrandTheme.Text);
                    break;
                case "Shortfall":
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.ForeColor = BrandTheme.DangerText;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
            }
        }

        public async Task LoadAsync()
        {
            await RunAsync(async ct =>
            {
                var asOf = _asOfDateEdit.EditValue is DateTime d ? d.Date : DateTime.Today;

                // Last 7 days ending on the selected date: today's KPI,
                // yesterday comparison and the sparkline all come from
                // this one query.
                var weekSales = await _salesService.GetAllAsync(
                    asOf.AddDays(-6), asOf.AddDays(1), null, null, null, ct);
                // Match the Sales page: money totals and invoice count
                // exclude voided/draft/hold bills.
                var countedWeek = weekSales
                    .Where(s => s.Status is "Completed" or "Returned" or "PartiallyReturned")
                    .ToList();
                var countedSales = countedWeek.Where(s => s.SaleDate.Date == asOf).ToList();
                var yesterdaySales = countedWeek
                    .Where(s => s.SaleDate.Date == asOf.AddDays(-1)).ToList();
                var todayTotal = countedSales.Sum(s => s.TotalAmount);
                var todayInvoices = countedSales.Count;
                var yesterdayTotal = yesterdaySales.Sum(s => s.TotalAmount);
                var yesterdayInvoices = yesterdaySales.Count;
                var salesSeries = Enumerable.Range(0, 7)
                    .Select(offset => countedWeek
                        .Where(s => s.SaleDate.Date == asOf.AddDays(offset - 6))
                        .Sum(s => s.TotalAmount))
                    .ToList();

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
                    .Select(s => new RecentSaleRow(
                        s.Id,
                        s.InvoiceNo ?? $"Sale #{s.Id}",
                        s.SaleDate,
                        s.Status ?? "Draft",
                        s.TotalAmount,
                        s.PaymentMethod ?? "Cash"))
                    .ToList();

                var topProducts = activeProducts
                    .OrderByDescending(p => p.StockQuantity * p.Price)
                    .Take(10)
                    .Select(p => new TopProductRow(
                        p.Name,
                        p.Sku,
                        p.StockQuantity,
                        p.Price,
                        p.StockQuantity * p.Price))
                    .ToList();

                var lowStockRows = lowStock
                    .Select(p => new LowStockRow(
                        p.Name,
                        p.Sku,
                        p.StockQuantity,
                        p.MinStockAlertLevel ?? 0,
                        (p.MinStockAlertLevel ?? 0) - p.StockQuantity))
                    .ToList();

                void Bind() => BindDashboard(todayTotal, todayInvoices,
                    yesterdayTotal, yesterdayInvoices, salesSeries, activeProducts.Count,
                    lowStock.Count, receivables, customers.Count, suppliers.Count,
                    recentSales, topProducts, lowStockRows);

                if (InvokeRequired)
                {
                    BeginInvoke(new Action(Bind));
                    return;
                }

                Bind();
            });
        }

        private void BindDashboard(decimal todayTotal, int todayInvoices,
            decimal yesterdayTotal, int yesterdayInvoices, List<decimal> salesSeries,
            int productCount, int lowStockCount, decimal receivables,
            int customerCount, int supplierCount,
            List<RecentSaleRow> recentSales, List<TopProductRow> topProducts,
            List<LowStockRow> lowStockRows)
        {
            _todaySalesValue.Text = CommercialListUi.Money(todayTotal);
            _todayInvoicesValue.Text = CommercialListUi.Count(todayInvoices);
            _productCountValue.Text = CommercialListUi.Count(productCount);
            _lowStockValue.Text = CommercialListUi.Count(lowStockCount);
            _outstandingValue.Text = CommercialListUi.Money(receivables);
            _customerCountValue.Text = CommercialListUi.Count(customerCount);
            _supplierCountValue.Text = CommercialListUi.Count(supplierCount);

            _lowStockValue.ForeColor = lowStockCount > 0 ? BrandTheme.WarningText : BrandTheme.PrimaryText;
            _outstandingValue.ForeColor = receivables > 0 ? BrandTheme.DangerText : BrandTheme.PrimaryText;

            SetTrend(_todaySalesTrend, todayTotal, yesterdayTotal);
            SetTrend(_todayInvoicesTrend, todayInvoices, yesterdayInvoices);
            if (_todaySalesCard.Sparkline != null)
                _todaySalesCard.Sparkline.Values = salesSeries;

            _lowStockTrend.Text = FormLocalizer.Translate(
                lowStockCount > 0 ? "⚠ Reorder needed" : "✓ Stock healthy");
            _lowStockTrend.ForeColor = lowStockCount > 0
                ? BrandTheme.WarningText : BrandTheme.PrimaryText;
            _outstandingTrend.Text = FormLocalizer.Translate(
                receivables > 0 ? "● Follow up" : "✓ All collected");
            _outstandingTrend.ForeColor = receivables > 0
                ? BrandTheme.DangerText : BrandTheme.PrimaryText;

            BindGrid(_recentSalesGrid, recentSales, _recentSalesCount, _recentSalesEmpty);
            BindGrid(_topProductsGrid, topProducts, _topProductsCount, _topProductsEmpty);
            BindGrid(_lowStockGrid, lowStockRows, _lowStockCount, _lowStockEmpty);

            _lastUpdated = DateTime.Now;
            UpdateLastUpdatedLabel();
        }

        /// <summary>▲/▼ percent change vs yesterday, coloured by direction.</summary>
        private static void SetTrend(NativeLabel label, decimal today, decimal yesterday)
        {
            if (yesterday == 0)
            {
                label.Text = today > 0
                    ? "▲ " + FormLocalizer.Translate("New vs yesterday")
                    : "● " + FormLocalizer.Translate("No change vs yesterday");
                label.ForeColor = today > 0 ? BrandTheme.PrimaryText : BrandTheme.MutedText;
                return;
            }
            var percent = (today - yesterday) / yesterday * 100m;
            var arrow = percent > 0 ? "▲" : percent < 0 ? "▼" : "●";
            label.Text = $"{arrow} {Math.Abs(percent):0.#}% " +
                FormLocalizer.Translate("vs yesterday");
            label.ForeColor = percent > 0
                ? BrandTheme.PrimaryText
                : percent < 0 ? BrandTheme.DangerText : BrandTheme.MutedText;
        }

        private static void BindGrid<T>(
            DataGridView grid, List<T> rows, NativeLabel countBadge, NativeLabel emptyHint)
        {
            grid.DataSource = new SortableBindingList<T>(rows);
            countBadge.Text = CommercialListUi.Count(rows.Count);
            emptyHint.Visible = rows.Count == 0;
        }

        private void UpdateLastUpdatedLabel()
        {
            if (_lastUpdatedLabel == null || IsDisposed) return;
            // Always defer: on a language change AsyncFormBase's own
            // Localize pass runs after this handler and would overwrite
            // the composite caption with the plain stored original.
            if (IsHandleCreated)
            {
                BeginInvoke(new Action(RenderLastUpdatedLabel));
                return;
            }
            RenderLastUpdatedLabel();
        }

        private void RenderLastUpdatedLabel()
        {
            if (_lastUpdatedLabel == null || IsDisposed) return;
            _lastUpdatedLabel.Text = _lastUpdated.HasValue
                ? $"{FormLocalizer.Translate("Daily Overview")}  •  " +
                  $"{FormLocalizer.Translate("Last updated")}: {_lastUpdated.Value:HH:mm:ss}"
                : FormLocalizer.Translate("Daily Overview");
        }

        private async Task LoadGuardedAsync()
        {
            if (_loadInFlight) return;
            _loadInFlight = true;
            if (_refreshButton != null) _refreshButton.Enabled = false;
            try { await LoadAsync(); }
            finally
            {
                _loadInFlight = false;
                if (_refreshButton != null && !IsDisposed) _refreshButton.Enabled = true;
            }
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
                FormLocalizer.LanguageChanged -= UpdateLastUpdatedLabel;
            base.Dispose(disposing);
        }
    }
}
