using System;
using System.Collections.Generic;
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
    /// List page for Stock Movements entity using the IInventoryService.
    /// </summary>
    public partial class StockMovementsListPage : ListPage<StockMovement, IInventoryService>
    {
        public StockMovementsListPage(IInventoryService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Stock Movements";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "MovementNo", HeaderText = "Movement #", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "MovementType", HeaderText = "Type", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "MovementDate", HeaderText = "Date", Width = 120, Visible = true, DefaultCellStyle = { Format = "g" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "LocationId", HeaderText = "Location", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "SupplierId", HeaderText = "Supplier", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "CustomerId", HeaderText = "Customer", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Reason", HeaderText = "Reason", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Status", Width = 100, Visible = true }
            });
        }

        protected override async Task<IEnumerable<StockMovement>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetStockMovementsAsync(null, null, cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var form = CreateEditForm(new StockMovement());
            if (form.ShowDialog(this) == DialogResult.OK)
            {
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(StockMovement entity)
        {
            using var form = CreateEditForm(entity);
            if (form.ShowDialog(this) == DialogResult.OK)
            {
                await LoadAsync();
            }
        }

        private StockMovementEditForm CreateEditForm(StockMovement movement)
        {
            return new StockMovementEditForm(
                _serviceProvider.GetRequiredService<IInventoryService>(),
                _serviceProvider.GetRequiredService<IProductService>(),
                _serviceProvider.GetRequiredService<ICustomerService>(),
                _serviceProvider.GetRequiredService<ISupplierService>(),
                _serviceProvider.GetRequiredService<ILocationService>(),
                movement);
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteStockMovementAsync(id, cancellationToken);
        }
    }
}
