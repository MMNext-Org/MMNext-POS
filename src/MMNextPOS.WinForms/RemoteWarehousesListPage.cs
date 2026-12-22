using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// List page for remote warehouse registrations (Starman partner sites).
    /// </summary>
    public partial class RemoteWarehousesListPage : ListPage<RemoteWarehouse, IRemoteWarehouseService>
    {
        public RemoteWarehousesListPage(IRemoteWarehouseService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Remote Warehouses";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Code", HeaderText = "Code", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Name", HeaderText = "Name", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ApiUrl", HeaderText = "API URL", Width = 250, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ContactInfo", HeaderText = "Contact", Width = 180, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "LastSyncAt", HeaderText = "Last Sync", Width = 140, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsActive", HeaderText = "Active", Width = 70, Visible = true }
            });
        }

        protected override async Task<IEnumerable<RemoteWarehouse>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetActiveAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<RemoteWarehouseEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new RemoteWarehouse();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(RemoteWarehouse entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<RemoteWarehouseEditForm>();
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
