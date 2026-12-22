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
    /// List page for Purchases entity using the generic ListPage base class.
    /// </summary>
    public partial class PurchasesListPage : ListPage<Purchase, IPurchaseService>
    {
        public PurchasesListPage(IPurchaseService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Purchases";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "InvoiceNo", HeaderText = "Invoice #", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "SupplierId", HeaderText = "Supplier", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "PurchaseDate", HeaderText = "Date", Width = 120, Visible = true, DefaultCellStyle = { Format = "g" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "TotalAmount", HeaderText = "Total", Width = 120, Visible = true, DefaultCellStyle = { Format = "c2" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "DiscountAmount", HeaderText = "Discount", Width = 100, Visible = true, DefaultCellStyle = { Format = "c2" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "TaxAmount", HeaderText = "Tax", Width = 100, Visible = true, DefaultCellStyle = { Format = "c2" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "NetAmount", HeaderText = "Net", Width = 120, Visible = true, DefaultCellStyle = { Format = "c2" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "PaidAmount", HeaderText = "Paid", Width = 100, Visible = true, DefaultCellStyle = { Format = "c2" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Status", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Notes", HeaderText = "Notes", Width = 200, Visible = true }
            });
        }

        protected override async Task<IEnumerable<Purchase>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<PurchaseEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Purchase();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Purchase entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<PurchaseEditForm>();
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
