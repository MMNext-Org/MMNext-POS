using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// List page for PurchaseReturns entity using the generic repository.
    /// </summary>
    public partial class PurchaseReturnsListPage : ListPage<PurchaseReturn, IPurchaseReturnRepository>
    {
        public PurchaseReturnsListPage(IPurchaseReturnRepository service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Purchase Returns";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ReturnNo", HeaderText = "Return #", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "PurchaseId", HeaderText = "Original Purchase", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "SupplierId", HeaderText = "Supplier", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ReturnDate", HeaderText = "Date", Width = 120, Visible = true, DefaultCellStyle = { Format = "g" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "TotalAmount", HeaderText = "Amount", Width = 120, Visible = true, DefaultCellStyle = { Format = "c2" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "Reason", HeaderText = "Reason", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Status", Width = 100, Visible = true }
            });
        }

        protected override async Task<IEnumerable<PurchaseReturn>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<PurchaseReturnEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new PurchaseReturn();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(PurchaseReturn entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<PurchaseReturnEditForm>();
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
