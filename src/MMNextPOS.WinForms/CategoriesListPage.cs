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
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Commercial POS categories page: KPI header (categories, active,
    /// products categorised, uncategorised products), status filter,
    /// live product count and stock value per category, sort order and
    /// active/inactive badge.
    /// </summary>
    public partial class CategoriesListPage : ListPage<Category, ICategoryService>
    {
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, (int Count, decimal Value)> _productStats = new();
        private bool _suppressFilterEvents;

        public CategoriesListPage(ICategoryService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Categories";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Active", "Inactive");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Categories", BrandTheme.Primary),
                ("Active Categories", BrandTheme.Accent),
                ("Products", BrandTheme.Warning),
                ("Uncategorized", BrandTheme.Danger));
            _searchBox.Properties.NullValuePrompt = "🔍 Code / Category Name...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try { _statusCombo.SelectedIndex = 0; }
            finally { _suppressFilterEvents = false; }
            base.ClearFilters();
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("Code", "Code", 120),
                CommercialListUi.TextColumn("Name", "Category Name", 240),
                CommercialListUi.TextColumn("Description", "Description", 300),
                CommercialListUi.TextColumn("ProductCount", "Products", 110),
                CommercialListUi.MoneyColumn("StockValue", "Stock Value", 150),
                CommercialListUi.TextColumn("DisplayOrder", "Sort Order", 110),
                CommercialListUi.TextColumn("IsActive", "Status", 120)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Category category) return;
            _productStats.TryGetValue(category.Id, out var stats);
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "ProductCount":
                    e.Value = stats.Count.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "StockValue":
                    e.Value = stats.Value.ToString("#,##0");
                    e.FormattingApplied = true;
                    break;
                case "DisplayOrder":
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(category.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, category.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        protected override async Task<IEnumerable<Category>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetAllAsync(cancellationToken)).ToList();

            var uncategorised = 0;
            try
            {
                var productService = _serviceProvider.GetService<IProductService>();
                if (productService != null)
                {
                    var products = await productService.GetAllAsync(cancellationToken);
                    var active = products.Where(p => p.IsActive).ToList();
                    uncategorised = active.Count(p => p.CategoryId == null);
                    _productStats = active
                        .Where(p => p.CategoryId != null)
                        .GroupBy(p => p.CategoryId!.Value)
                        .ToDictionary(g => g.Key, g => (
                            g.Count(),
                            g.Sum(p => (p.CostPrice ?? 0m) * Math.Max(p.StockQuantity, 0))));
                    if (_kpiValues.Length >= 4)
                        _kpiValues[2].Text = CommercialListUi.Count(active.Count);
                }
            }
            catch
            {
                // Product counts are display-only; never block the list.
            }

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(all.Count(c => c.IsActive));
                _kpiValues[3].Text = CommercialListUi.Count(uncategorised);
            }

            IEnumerable<Category> filtered = all;
            if (_statusCombo.Text == "Active") filtered = filtered.Where(c => c.IsActive);
            else if (_statusCombo.Text == "Inactive") filtered = filtered.Where(c => !c.IsActive);
            return filtered.OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name).ToList();
        }

        protected override IQueryable<Category> ApplySearchFilter(IQueryable<Category> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var kw = searchText.ToLowerInvariant();
            return query.Where(c =>
                (c.Code ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                (c.Name ?? string.Empty).ToLowerInvariant().Contains(kw));
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<CategoryEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Category();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Category entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<CategoryEditForm>();
            dialog.LoadEntityData(entity);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                dialog.SaveEntityData(entity);
                await _service.UpdateAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteAsync(id, cancellationToken);
        }
    }
}
