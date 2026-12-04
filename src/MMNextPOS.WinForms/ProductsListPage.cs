using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;



namespace MMNextPOS.WinForms
{
    /// <summary>
    /// List page for Products entity using the generic ListPage base class.
    /// Implements create/edit/delete via ProductEditForm and in-memory search
    /// over SKU, Name, and Barcode.
    /// </summary>
    public partial class ProductsListPage : ListPage<Product, IProductService>
    {
        private SimpleButton _stockEntryButton = null!;
        private SimpleButton _stockIssueButton = null!;
        private SimpleButton _stockAdjustmentButton = null!;
        private SimpleButton _stockMovementsButton = null!;

        public ProductsListPage(IProductService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            // Stock operation toolbar buttons (appended after the standard toolbar
            // buttons created by ListPage.InitializeComponent).
            _stockEntryButton = AppendToolbarButton("Stock Entry", async (s, e) => await OnStockEntryAsync(), 910, 100);
            _stockIssueButton = AppendToolbarButton("Stock Issue", async (s, e) => await OnStockIssueAsync(), 1020, 100);
            _stockAdjustmentButton = AppendToolbarButton("Adjust", async (s, e) => await OnStockAdjustmentAsync(), 1130, 80);
            _stockMovementsButton = AppendToolbarButton("Movements", async (s, e) => await OnStockMovementsAsync(), 1220, 100);
        }

        protected override string GetPageTitle() => "Products";

        protected override void ConfigureColumns(GridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new GridColumn { FieldName = "Id", Caption = "ID", Width = 60, Visible = true },
                new GridColumn { FieldName = "Sku", Caption = "SKU", Width = 150, Visible = true },
                new GridColumn { FieldName = "Name", Caption = "Product Name", Width = 250, Visible = true },
                new GridColumn { FieldName = "Barcode", Caption = "Barcode", Width = 140, Visible = true },
                new GridColumn { FieldName = "Price", Caption = "Price", Width = 100, Visible = true },
                new GridColumn { FieldName = "StockQuantity", Caption = "Stock", Width = 80, Visible = true },
                new GridColumn { FieldName = "MinStockAlertLevel", Caption = "Min Stock", Width = 80, Visible = true },
                new GridColumn { FieldName = "IsActive", Caption = "Active", Width = 70, Visible = true }
            });
        }

        protected override async Task<IEnumerable<Product>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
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
            if (_gridView.FocusedRowHandle < 0) return null;
            return _gridView.GetRow(_gridView.FocusedRowHandle) as Product;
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
