using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Reports;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Commercial POS products page: KPI header (total products, low
    /// stock, out of stock, stock value at cost), category / stock-status
    /// filters, SKU + barcode, cost / price / margin %, coloured stock
    /// badge (in / low / out), nearest batch expiry warning, barcode
    /// label print for the selected product, plus the existing stock
    /// entry / issue / adjustment / movements actions. Delete is a soft
    /// deactivate; Delete/Export stay role-gated by MainForm
    /// (Cashier/Warehouse blocked).
    /// </summary>
    public partial class ProductsListPage : ListPage<Product, IProductService>
    {
        private NativeButton _stockEntryButton = null!;
        private NativeButton _stockIssueButton = null!;
        private NativeButton _stockAdjustmentButton = null!;
        private NativeButton _stockMovementsButton = null!;
        private NativeButton _labelButton = null!;
        private NativeComboBoxEdit _categoryFilter = null!;
        private NativeComboBoxEdit _stockFilter = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, string> _categoryNames = new();
        private Dictionary<int, DateTime> _nearestExpiry = new();
        private bool _suppressFilterEvents;

        public ProductsListPage(IProductService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Products";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            _stockEntryButton = AppendToolbarButton("Stock Entry", async (s, e) => await OnStockEntryAsync(), 130);
            _stockIssueButton = AppendToolbarButton("Stock Issue", async (s, e) => await OnStockIssueAsync(), 130);
            _stockAdjustmentButton = AppendToolbarButton("Adjust", async (s, e) => await OnStockAdjustmentAsync(), 110);
            _stockMovementsButton = AppendToolbarButton("Movements", async (s, e) => await OnStockMovementsAsync(), 140);
            _labelButton = AppendToolbarButton("🏷 Barcode Label", async (s, e) => await OnPrintLabelAsync(), 190);
            _labelButton.ToolTip = "Print barcode label for the selected product";
            _labelButton.Enabled = false;

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _categoryFilter = CommercialListUi.AddFilterCombo(bar, "Category", 230, "All");
            _stockFilter = CommercialListUi.AddFilterCombo(bar, "Stock Status", 210,
                "All", "In Stock", "Low Stock", "Out of Stock", "Inactive");
            _categoryFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _stockFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Total Products", BrandTheme.Primary),
                ("Low Stock", BrandTheme.Warning),
                ("Out of Stock", BrandTheme.Danger),
                ("Stock Value", BrandTheme.Accent));

            _searchBox.Properties.NullValuePrompt = "🔍 SKU / Product Name / Barcode...";
            _grid.SelectionChanged += (s, e) => _labelButton.Enabled = SelectedEntity != null;
            _grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try
            {
                _categoryFilter.SelectedIndex = 0;
                _stockFilter.SelectedIndex = 0;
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
                CommercialListUi.TextColumn("Sku", "SKU", 130),
                CommercialListUi.TextColumn("Name", "Product Name", 240),
                CommercialListUi.TextColumn("CategoryId", "Category", 140),
                CommercialListUi.TextColumn("Barcode", "Barcode", 150),
                CommercialListUi.MoneyColumn("CostPrice", "Cost Price", 110),
                CommercialListUi.MoneyColumn("Price", "Selling Price", 120),
                CommercialListUi.TextColumn("Margin", "Margin %", 100),
                CommercialListUi.TextColumn("StockQuantity", "Stock", 90),
                CommercialListUi.TextColumn("StockStatus", "Stock Status", 140),
                CommercialListUi.TextColumn("Expiry", "Nearest Expiry", 150),
                CommercialListUi.TextColumn("IsActive", "Status", 110)
            });
        }

        private static string StockState(Product p)
        {
            if (!p.IsActive) return "Inactive";
            if (p.StockQuantity <= 0) return "Out of Stock";
            if (p.MinStockAlertLevel is > 0 && p.StockQuantity <= p.MinStockAlertLevel.Value)
                return "Low Stock";
            return "In Stock";
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Product product) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "CategoryId":
                    e.Value = product.CategoryId is int cid
                        && _categoryNames.TryGetValue(cid, out var name)
                        ? name
                        : FormLocalizer.Translate("Uncategorized");
                    e.FormattingApplied = true;
                    break;
                case "CostPrice":
                    e.Value = product.CostPrice is > 0
                        ? product.CostPrice.Value.ToString("#,##0")
                        : "—";
                    e.FormattingApplied = true;
                    break;
                case "Margin":
                    if (product.CostPrice is > 0 && product.Price > 0)
                    {
                        var margin = (product.Price - product.CostPrice.Value) / product.Price * 100m;
                        e.Value = margin.ToString("0.0") + "%";
                        if (margin < 0 && e.CellStyle != null)
                        {
                            e.CellStyle.ForeColor = BrandTheme.DangerText;
                            e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                        }
                    }
                    else
                    {
                        e.Value = "—";
                    }
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                    break;
                case "StockQuantity":
                    e.Value = product.StockQuantity.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "StockStatus":
                    var state = StockState(product);
                    e.Value = FormLocalizer.Translate(state);
                    e.FormattingApplied = true;
                    switch (state)
                    {
                        case "In Stock":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                            break;
                        case "Low Stock":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                            break;
                        case "Out of Stock":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                            break;
                        default:
                            CommercialListUi.StatusBadge(e.CellStyle, "Inactive");
                            break;
                    }
                    break;
                case "Expiry":
                    if (_nearestExpiry.TryGetValue(product.Id, out var expiry))
                    {
                        var days = (expiry.Date - DateTime.Today).Days;
                        e.Value = expiry.ToString("yyyy-MM-dd")
                            + (days < 0 ? " ⚠" : days <= 30 ? $" ({days}d) ⚠" : string.Empty);
                        if (days <= 30 && e.CellStyle != null)
                        {
                            e.CellStyle.ForeColor = BrandTheme.DangerText;
                            e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                        }
                    }
                    else
                    {
                        e.Value = "—";
                    }
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(product.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, product.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        protected override async Task<IEnumerable<Product>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetAllAsync(cancellationToken)).ToList();
            await LoadLookupsAsync(cancellationToken);
            UpdateKpis(all);

            IEnumerable<Product> filtered = all;
            if (_categoryFilter.Text != "All")
            {
                filtered = filtered.Where(p =>
                    p.CategoryId is int cid
                    && _categoryNames.TryGetValue(cid, out var name)
                    && name == _categoryFilter.Text);
            }
            if (_stockFilter.Text != "All")
                filtered = filtered.Where(p => StockState(p) == _stockFilter.Text);

            return filtered.OrderBy(p => p.Name).ToList();
        }

        private async Task LoadLookupsAsync(CancellationToken cancellationToken)
        {
            try
            {
                var categoryService = _serviceProvider.GetService<ICategoryService>();
                if (categoryService != null)
                {
                    var categories = await categoryService.GetAllAsync(cancellationToken);
                    _categoryNames = categories.ToDictionary(c => c.Id, c => c.Name);
                    RefreshCategoryFilter(categories);
                }
            }
            catch
            {
                // Category names are display-only; never block the product list.
            }

            try
            {
                var batchRepo = _serviceProvider.GetService<ISerialBatchRepository>();
                if (batchRepo != null)
                {
                    var batches = await batchRepo.GetAllAsync(cancellationToken);
                    _nearestExpiry = batches
                        .Where(b => b.IsActive && b.RemainingQuantity > 0)
                        .GroupBy(b => b.ProductId)
                        .ToDictionary(g => g.Key, g => g.Min(b => b.ExpiryDate));
                }
            }
            catch
            {
                // Expiry warning is best-effort display data.
            }
        }

        private void RefreshCategoryFilter(IReadOnlyList<Category> categories)
        {
            var names = categories.Where(c => c.IsActive).Select(c => c.Name)
                .OrderBy(n => n).ToList();
            var current = _categoryFilter.Text;
            var existing = _categoryFilter.Properties.Items.Cast<object>()
                .Select(i => i?.ToString() ?? string.Empty).ToList();
            if (existing.SequenceEqual(new[] { "All" }.Concat(names))) return;

            _suppressFilterEvents = true;
            try
            {
                _categoryFilter.Properties.Items.Clear();
                _categoryFilter.Properties.Items.Add("All");
                _categoryFilter.Properties.Items.AddRange(names.ToArray());
                var index = names.IndexOf(current);
                _categoryFilter.SelectedIndex = index >= 0 ? index + 1 : 0;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
        }

        private void UpdateKpis(IReadOnlyList<Product> all)
        {
            if (_kpiValues.Length < 4) return;
            var active = all.Where(p => p.IsActive).ToList();
            _kpiValues[0].Text = CommercialListUi.Count(active.Count);
            _kpiValues[1].Text = CommercialListUi.Count(
                active.Count(p => StockState(p) == "Low Stock"));
            _kpiValues[2].Text = CommercialListUi.Count(
                active.Count(p => StockState(p) == "Out of Stock"));
            _kpiValues[3].Text = CommercialListUi.Money(active.Sum(
                p => (p.CostPrice ?? 0m) * Math.Max(p.StockQuantity, 0)));
        }

        private async Task OnPrintLabelAsync()
        {
            var product = SelectedEntity;
            if (product == null)
            {
                ShowInfo("Select a product first.");
                return;
            }
            var report = new BarcodeLabelsReport(_service);
            await report.PopulateAsync(new List<int> { product.Id }, null, false, CancellationToken);
            report.ShowPreview(this);
        }

        protected override IQueryable<Product> ApplySearchFilter(IQueryable<Product> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var kw = searchText.ToLowerInvariant();
            return query.Where(p =>
                (p.Sku ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                (p.Name ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                (p.Barcode ?? string.Empty).ToLowerInvariant().Contains(kw));
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<ProductEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Product();
                dialog.SaveEntityData(entity);

                // Guard: unique SKU and barcode before persisting.
                var all = await _service.GetAllAsync(CancellationToken);
                if (all.Any(p => string.Equals(p.Sku, entity.Sku, StringComparison.OrdinalIgnoreCase)))
                {
                    ShowError($"SKU '{entity.Sku}' already exists.");
                    return;
                }
                if (!string.IsNullOrWhiteSpace(entity.Barcode) &&
                    all.Any(p => string.Equals(p.Barcode, entity.Barcode, StringComparison.OrdinalIgnoreCase)))
                {
                    ShowError($"Barcode '{entity.Barcode}' already exists.");
                    return;
                }

                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
                ShowInfo($"Product '{entity.Sku}' created.");
            }
        }

        protected override async Task OnEditAsync(Product entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<ProductEditForm>();
            dialog.LoadEntityData(entity);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                dialog.SaveEntityData(entity);

                // Guard: unique SKU and barcode, excluding this product.
                var all = await _service.GetAllAsync(CancellationToken);
                if (all.Any(p => p.Id != entity.Id &&
                    string.Equals(p.Sku, entity.Sku, StringComparison.OrdinalIgnoreCase)))
                {
                    ShowError($"SKU '{entity.Sku}' already exists.");
                    return;
                }
                if (!string.IsNullOrWhiteSpace(entity.Barcode) &&
                    all.Any(p => p.Id != entity.Id &&
                        string.Equals(p.Barcode, entity.Barcode, StringComparison.OrdinalIgnoreCase)))
                {
                    ShowError($"Barcode '{entity.Barcode}' already exists.");
                    return;
                }

                await _service.UpdateAsync(entity, CancellationToken);
                await LoadAsync();
                ShowInfo($"Product '{entity.Sku}' updated.");
            }
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            // Soft delete: deactivate the product so historical sales/references
            // are preserved while it disappears from active lists.
            var product = await _service.GetByIdAsync(id, cancellationToken);
            if (product == null) return;

            if (ShowConfirm($"Deactivate product '{product.Sku}'?"))
            {
                product.IsActive = false;
                await _service.UpdateAsync(product, cancellationToken);
                await LoadAsync();
                ShowInfo("Product deactivated.");
            }
        }

        // ───────────────────────── Stock operation handlers ─────────────────────────

        private Product? GetFocusedProduct()
        {
            return SelectedEntity;
        }

        private async Task OnStockEntryAsync()
        {
            var product = GetFocusedProduct();
            if (product == null)
            {
                ShowInfo("Select a product first.");
                return;
            }

            using var dialog = ActivatorUtilities.CreateInstance<StockEntryForm>(_serviceProvider, product);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                await LoadAsync();
                ShowInfo($"Stock entry posted for '{product.Sku}'.");
            }
        }

        private async Task OnStockIssueAsync()
        {
            var product = GetFocusedProduct();
            if (product == null)
            {
                ShowInfo("Select a product first.");
                return;
            }

            using var dialog = ActivatorUtilities.CreateInstance<StockIssueForm>(_serviceProvider, product);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                await LoadAsync();
                ShowInfo($"Stock issue posted for '{product.Sku}'.");
            }
        }

        private async Task OnStockAdjustmentAsync()
        {
            var product = GetFocusedProduct();
            if (product == null)
            {
                ShowInfo("Select a product first.");
                return;
            }

            using var dialog = ActivatorUtilities.CreateInstance<StockAdjustmentForm>(_serviceProvider, product);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                await LoadAsync();
                ShowInfo($"Stock adjustment posted for '{product.Sku}'.");
            }
        }

        private Task OnStockMovementsAsync()
        {
            using var movementsPage = _serviceProvider.GetRequiredService<StockMovementsListPage>();
            movementsPage.ShowDialog(this);
            return Task.CompletedTask;
        }
    }
}
