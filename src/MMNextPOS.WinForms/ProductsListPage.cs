using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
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
            _stockEntryButton = AppendToolbarButton("Stock Entry", async (s, e) => await OnStockEntryAsync(), 100);
            _stockIssueButton = AppendToolbarButton("Stock Issue", async (s, e) => await OnStockIssueAsync(), 100);
            _stockAdjustmentButton = AppendToolbarButton("Adjust", async (s, e) => await OnStockAdjustmentAsync(), 80);
            _stockMovementsButton = AppendToolbarButton("Movements", async (s, e) => await OnStockMovementsAsync(), 100);
        }

        protected override string GetPageTitle() => "Products";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Sku", HeaderText = "SKU", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Name", HeaderText = "Product Name", Width = 250, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Barcode", HeaderText = "Barcode", Width = 140, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Price", HeaderText = "Price", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "StockQuantity", HeaderText = "Stock", Width = 80, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "MinStockAlertLevel", HeaderText = "Min Stock", Width = 80, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsActive", HeaderText = "Active", Width = 70, Visible = true }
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
