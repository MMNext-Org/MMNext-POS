using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Commercial POS sale-price-history page: KPI header (price
    /// changes, increases, decreases, average change), product /
    /// period / direction filters, change amount + percent with
    /// up/down trend badges, changed-by user name, and a price-trend
    /// chart for the selected product. Still a read-only audit
    /// register — price changes are recorded from the product screen.
    /// </summary>
    public partial class SalePriceHistoryListPage : ListPage<SalePriceHistory, ISalePriceHistoryService>
    {
        private NativeComboBoxEdit _productFilter = null!;
        private NativeComboBoxEdit _periodFilter = null!;
        private NativeComboBoxEdit _directionFilter = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Panel _trendPanel = null!;
        private NativeLabel _trendTitle = null!;
        private IReadOnlyDictionary<int, Product> _productsById = new Dictionary<int, Product>();
        private IReadOnlyDictionary<int, User> _usersById = new Dictionary<int, User>();
        private List<SalePriceHistory> _allItems = new();
        private bool _suppressFilterEvents;

        public SalePriceHistoryListPage(ISalePriceHistoryService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Sale Price History";

        // Audit register: history rows must not be created/edited/deleted here.
        protected override bool ShowNewButton => false;
        protected override bool ShowEditButton => false;
        protected override bool ShowDeleteButton => false;

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _productFilter = CommercialListUi.AddFilterCombo(bar, "Product", 260);
            _periodFilter = CommercialListUi.AddFilterCombo(bar, "Period", 190,
                "All", "Today", "This Week", "This Month");
            _directionFilter = CommercialListUi.AddFilterCombo(bar, "Direction", 200,
                "All", "Price Increase", "Price Decrease");
            foreach (var combo in new[] { _productFilter, _periodFilter, _directionFilter })
                combo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Price Changes", BrandTheme.Primary),
                ("Price Increases", BrandTheme.Danger),
                ("Price Decreases", BrandTheme.Accent),
                ("Average Change", BrandTheme.Warning));

            _trendPanel = new Panel
            {
                Width = 1120,
                Height = 150,
                BackColor = BrandTheme.Surface,
                Margin = new Padding(4, 2, 4, 4)
            };
            _trendTitle = new NativeLabel
            {
                Text = "Price Trend",
                Dock = DockStyle.Top,
                Height = 30,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold),
                ForeColor = BrandTheme.PrimaryText,
                BackColor = BrandTheme.Surface,
                Padding = new Padding(12, 6, 12, 2)
            };
            _trendPanel.Controls.Add(_trendTitle);
            _trendPanel.Paint += TrendPanel_Paint;

            var flow = _toolbar.Controls.OfType<FlowLayoutPanel>().First();
            flow.Controls.Add(_trendPanel);
            flow.SetFlowBreak(_trendPanel, true);
            CommercialListUi.MakeResponsiveWidth(_trendPanel, flow);

            _searchBox.Properties.NullValuePrompt = "🔍 Product / SKU / Reason...";
            _grid.SelectionChanged += (s, e) => _trendPanel.Invalidate();
            _grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try
            {
                if (_productFilter.Items.Count > 0) _productFilter.SelectedIndex = 0;
                _periodFilter.SelectedIndex = 0;
                _directionFilter.SelectedIndex = 0;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
            base.ClearFilters();
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("ProductId", "Product", 260),
                CommercialListUi.MoneyColumn("OldPrice", "Old Price", 130),
                CommercialListUi.MoneyColumn("NewPrice", "New Price", 130),
                CommercialListUi.MoneyColumn("ChangeAmount", "Change", 130),
                CommercialListUi.TextColumn("ChangePercent", "Change %", 120),
                CommercialListUi.TextColumn("Trend", "Trend", 120),
                CommercialListUi.TextColumn("EffectiveDate", "Effective Date", 170),
                CommercialListUi.TextColumn("ChangedByUserId", "Changed By", 170),
                CommercialListUi.TextColumn("Reason", "Reason", 260)
            });
        }

        private static decimal ChangePercent(SalePriceHistory item) =>
            item.OldPrice == 0 ? 0 : (item.NewPrice - item.OldPrice) / item.OldPrice * 100m;

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not SalePriceHistory item) return;
            var column = _grid.Columns[e.ColumnIndex].DataPropertyName;
            var change = item.NewPrice - item.OldPrice;

            switch (column)
            {
                case "ProductId":
                    e.Value = _productsById.TryGetValue(item.ProductId, out var product)
                        ? $"{product.Name} ({product.Sku})"
                        : $"#{item.ProductId}";
                    e.FormattingApplied = true;
                    break;
                case "NewPrice":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    break;
                case "ChangeAmount":
                    e.Value = $"{(change > 0 ? "+" : string.Empty)}{change:#,##0}";
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.ForeColor = change > 0 ? BrandTheme.DangerText
                            : change < 0 ? BrandTheme.PrimaryText : BrandTheme.MutedText;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "ChangePercent":
                    var percent = ChangePercent(item);
                    e.Value = $"{(percent > 0 ? "+" : string.Empty)}{percent:0.0}%";
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                    break;
                case "Trend":
                    e.Value = change > 0 ? "▲ " + FormLocalizer.Translate("Increase")
                        : change < 0 ? "▼ " + FormLocalizer.Translate("Decrease")
                        : "—";
                    e.FormattingApplied = true;
                    if (change > 0)
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                    else if (change < 0)
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                    else if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "EffectiveDate":
                    e.Value = item.EffectiveDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                    e.FormattingApplied = true;
                    break;
                case "ChangedByUserId":
                    e.Value = item.ChangedByUserId.HasValue
                        && _usersById.TryGetValue(item.ChangedByUserId.Value, out var user)
                            ? user.FullName ?? user.Username
                            : "—";
                    e.FormattingApplied = true;
                    break;
            }
        }

        protected override async Task<IEnumerable<SalePriceHistory>> GetItemsAsync(CancellationToken cancellationToken)
        {
            _allItems = (await _service.GetAllAsync(cancellationToken)).ToList();
            await LoadLookupsAsync(cancellationToken);
            UpdateKpis(_allItems);

            IEnumerable<SalePriceHistory> filtered = _allItems;
            var today = DateTime.Today;
            filtered = _periodFilter.Text switch
            {
                "Today" => filtered.Where(i => i.EffectiveDate.ToLocalTime().Date == today),
                "This Week" => filtered.Where(i => i.EffectiveDate.ToLocalTime().Date >= today.AddDays(-6)),
                "This Month" => filtered.Where(i =>
                    i.EffectiveDate.ToLocalTime().Year == today.Year
                    && i.EffectiveDate.ToLocalTime().Month == today.Month),
                _ => filtered
            };

            filtered = _directionFilter.Text switch
            {
                "Price Increase" => filtered.Where(i => i.NewPrice > i.OldPrice),
                "Price Decrease" => filtered.Where(i => i.NewPrice < i.OldPrice),
                _ => filtered
            };

            var selectedProduct = _productFilter.SelectedItem as string;
            if (!string.IsNullOrEmpty(selectedProduct) && selectedProduct != "All")
            {
                var product = _productsById.Values.FirstOrDefault(
                    p => $"{p.Name} ({p.Sku})" == selectedProduct);
                if (product != null)
                    filtered = filtered.Where(i => i.ProductId == product.Id);
            }

            var result = filtered.OrderByDescending(i => i.EffectiveDate).ToList();
            _trendPanel.Invalidate();
            return result;
        }

        private async Task LoadLookupsAsync(CancellationToken cancellationToken)
        {
            var productService = _serviceProvider.GetService<IProductService>();
            if (productService != null)
            {
                var products = await productService.GetAllAsync(cancellationToken);
                _productsById = products.ToDictionary(p => p.Id);
                PopulateProductFilter(products);
            }

            var userService = _serviceProvider.GetService<IUserService>();
            if (userService != null)
            {
                var users = await userService.GetAllAsync(cancellationToken);
                _usersById = users.ToDictionary(u => u.Id);
            }
        }

        private void PopulateProductFilter(IReadOnlyList<Product> products)
        {
            var current = _productFilter.Text;
            _suppressFilterEvents = true;
            try
            {
                _productFilter.Properties.Items.Clear();
                _productFilter.Properties.Items.Add("All");
                foreach (var product in products.OrderBy(p => p.Name))
                    _productFilter.Properties.Items.Add($"{product.Name} ({product.Sku})");
                var index = _productFilter.Properties.Items.IndexOf(current);
                _productFilter.SelectedIndex = index >= 0 ? index : 0;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
        }

        private void UpdateKpis(IReadOnlyList<SalePriceHistory> all)
        {
            if (_kpiValues.Length < 4) return;
            _kpiValues[0].Text = CommercialListUi.Count(all.Count);
            _kpiValues[1].Text = CommercialListUi.Count(all.Count(i => i.NewPrice > i.OldPrice));
            _kpiValues[2].Text = CommercialListUi.Count(all.Count(i => i.NewPrice < i.OldPrice));
            var average = all.Count == 0 ? 0 : all.Average(ChangePercent);
            _kpiValues[3].Text = $"{(average > 0 ? "+" : string.Empty)}{average:0.0}%";
        }

        protected override IQueryable<SalePriceHistory> ApplyDateFromFilter(
            IQueryable<SalePriceHistory> query, DateTime dateFrom) =>
            query.Where(i => i.EffectiveDate >= dateFrom);

        protected override IQueryable<SalePriceHistory> ApplyDateToFilter(
            IQueryable<SalePriceHistory> query, DateTime dateTo) =>
            query.Where(i => i.EffectiveDate <= dateTo);

        /// <summary>
        /// Price-trend line chart for the selected row's product (or the
        /// most recently changed product when nothing is selected).
        /// </summary>
        private void TrendPanel_Paint(object? sender, PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var productId = SelectedEntity?.ProductId
                ?? _allItems.OrderByDescending(i => i.EffectiveDate).FirstOrDefault()?.ProductId;
            if (productId == null)
            {
                _trendTitle.Text = FormLocalizer.Translate("Price Trend");
                return;
            }

            var points = _allItems
                .Where(i => i.ProductId == productId.Value)
                .OrderBy(i => i.EffectiveDate)
                .ToList();
            var productName = _productsById.TryGetValue(productId.Value, out var product)
                ? product.Name
                : $"#{productId.Value}";
            _trendTitle.Text = $"{FormLocalizer.Translate("Price Trend")} — {productName}";

            if (points.Count == 0) return;

            // Series: first old price, then each new price in order.
            var series = new List<decimal> { points[0].OldPrice };
            series.AddRange(points.Select(p => p.NewPrice));

            var chart = new Rectangle(56, 44, _trendPanel.Width - 90, _trendPanel.Height - 72);
            var min = series.Min();
            var max = series.Max();
            if (max == min) { max += 1; min -= 1; }
            var padding = (max - min) * 0.1m;
            max += padding;
            min -= padding;

            using var axisPen = new Pen(BrandTheme.Border, 1);
            graphics.DrawLine(axisPen, chart.Left, chart.Bottom, chart.Right, chart.Bottom);
            graphics.DrawLine(axisPen, chart.Left, chart.Top, chart.Left, chart.Bottom);

            using var labelFont = new Font(BrandTheme.FontFamily, 9F);
            using var labelBrush = new SolidBrush(BrandTheme.MutedText);
            graphics.DrawString($"{series.Max():#,##0}", labelFont, labelBrush, 4, chart.Top - 4);
            graphics.DrawString($"{series.Min():#,##0}", labelFont, labelBrush, 4, chart.Bottom - 14);

            var coords = new PointF[series.Count];
            for (var i = 0; i < series.Count; i++)
            {
                var x = series.Count == 1
                    ? chart.Left + chart.Width / 2f
                    : chart.Left + chart.Width * i / (float)(series.Count - 1);
                var y = chart.Bottom - chart.Height * (float)((series[i] - min) / (max - min));
                coords[i] = new PointF(x, y);
            }

            if (coords.Length > 1)
            {
                using var linePen = new Pen(BrandTheme.Primary, 2.5f);
                graphics.DrawLines(linePen, coords);
            }

            using var dotBrush = new SolidBrush(BrandTheme.Accent);
            foreach (var point in coords)
                graphics.FillEllipse(dotBrush, point.X - 4, point.Y - 4, 8, 8);

            var last = series[^1];
            using var lastFont = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
            using var lastBrush = new SolidBrush(BrandTheme.PrimaryDark);
            graphics.DrawString(CommercialListUi.Money(last), lastFont, lastBrush,
                Math.Min(coords[^1].X + 8, chart.Right - 90), coords[^1].Y - 10);
        }

        protected override Task OnNewAsync()
        {
            ShowInfo("Price changes are recorded from the product edit screen.");
            return Task.CompletedTask;
        }

        protected override Task OnEditAsync(SalePriceHistory entity)
        {
            ShowInfo("Price history is an audit register and cannot be edited.");
            return Task.CompletedTask;
        }

        protected override Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            // Unreachable (Delete button hidden); keep the register intact
            // even if a future caller wires delete up again.
            ShowInfo("Price history is an audit register and cannot be deleted.");
            return Task.CompletedTask;
        }
    }
}
