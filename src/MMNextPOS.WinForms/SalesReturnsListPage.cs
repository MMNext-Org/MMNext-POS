using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// List page for SalesReturns entity using the generic ListPage base class.
    /// </summary>
    public partial class SalesReturnsListPage : ListPage<SalesReturn, ISalesReturnService>
    {
        public SalesReturnsListPage(ISalesReturnService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Sales Returns";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ReturnNo", HeaderText = "Return #", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "SaleId", HeaderText = "Original Sale", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "CustomerId", HeaderText = "Customer", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ReturnDate", HeaderText = "Date", Width = 120, Visible = true, DefaultCellStyle = { Format = "g" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "TotalAmount", HeaderText = "Amount", Width = 120, Visible = true, DefaultCellStyle = { Format = "c2" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "Reason", HeaderText = "Reason", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Status", Width = 100, Visible = true }
            });
        }

        protected override async Task<IEnumerable<SalesReturn>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<SalesReturnEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new SalesReturn();
                dialog.SaveEntityData(entity);
                // POS standard: refunds are manager-approved at the till.
                var (allowed, _) = await PosUiGuard.EnsurePermissionAsync(
                    this, _serviceProvider, PosPermissions.SaleRefund,
                    $"Refund {entity.TotalAmount:N0} Ks for sale #{entity.SaleId}");
                if (!allowed)
                {
                    ShowInfo("Refund cancelled — manager approval is required.");
                    return;
                }
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(SalesReturn entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<SalesReturnEditForm>();
            dialog.LoadEntityData(entity);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                dialog.SaveEntityData(entity);
                var (allowed, _) = await PosUiGuard.EnsurePermissionAsync(
                    this, _serviceProvider, PosPermissions.SaleRefund,
                    $"Edit refund {entity.ReturnNo} ({entity.TotalAmount:N0} Ks)");
                if (!allowed)
                {
                    ShowInfo("Refund edit cancelled — manager approval is required.");
                    return;
                }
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
