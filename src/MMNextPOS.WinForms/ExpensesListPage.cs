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
    /// List page for Expenses entity using the generic ListPage base class.
    /// </summary>
    public partial class ExpensesListPage : ListPage<Expense, IExpenseService>
    {
        public ExpensesListPage(IExpenseService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Expenses";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ExpenseNo", HeaderText = "Expense #", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ExpenseTypeId", HeaderText = "Type", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ExpenseDate", HeaderText = "Date", Width = 120, Visible = true, DefaultCellStyle = { Format = "g" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "Amount", HeaderText = "Amount", Width = 120, Visible = true, DefaultCellStyle = { Format = "c2" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "PaymentMethod", HeaderText = "Method", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "LocationId", HeaderText = "Location", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "VendorId", HeaderText = "Vendor", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Description", HeaderText = "Description", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Status", Width = 100, Visible = true }
            });
        }

        protected override async Task<IEnumerable<Expense>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<ExpenseEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Expense();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Expense entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<ExpenseEditForm>();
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
