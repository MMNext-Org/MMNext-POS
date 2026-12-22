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
    /// List page for Payments entity using the generic ListPage base class.
    /// </summary>
    public partial class PaymentsListPage : ListPage<Payment, IPaymentService>
    {
        public PaymentsListPage(IPaymentService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Payments";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "PaymentNo", HeaderText = "Payment #", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "PaymentType", HeaderText = "Type", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Method", HeaderText = "Method", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Amount", HeaderText = "Amount", Width = 120, Visible = true, DefaultCellStyle = { Format = "c2" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "PaymentDate", HeaderText = "Date", Width = 120, Visible = true, DefaultCellStyle = { Format = "g" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "SaleId", HeaderText = "Sale", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "PurchaseId", HeaderText = "Purchase", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "CustomerId", HeaderText = "Customer", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "SupplierId", HeaderText = "Supplier", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Status", Width = 100, Visible = true }
            });
        }

        protected override async Task<IEnumerable<Payment>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<PaymentEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Payment();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Payment entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<PaymentEditForm>();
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
