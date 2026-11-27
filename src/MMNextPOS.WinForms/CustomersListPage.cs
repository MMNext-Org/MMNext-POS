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
    /// List page for Customers entity using the generic ListPage base class.
    /// </summary>
    public partial class CustomersListPage : ListPage<Customer, ICustomerService>
    {
        private readonly ISalesService _salesService;

        public CustomersListPage(ICustomerService service, ISalesService salesService, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
        }

        /// <summary>
        /// Adds the "Import CSV" toolbar button (Admin/Manager only - controlled by MainForm).
        /// Opens the bulk customer import dialog and reloads the grid on success.
        /// </summary>
        public void AddImportButton()
        {
            AppendToolbarButton("Import CSV", async (s, e) => await OpenImportDialogAsync());
        }

        private async Task OpenImportDialogAsync()
        {
            using var dialog = new CustomerImportDialog(_service);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                await LoadAsync();
            }
        }

        protected override string GetPageTitle() => "Customers";

        protected override void ConfigureColumns(GridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new GridColumn { FieldName = "Id", Caption = "ID", Width = 60, Visible = true },
                new GridColumn { FieldName = "Name", Caption = "Customer Name", Width = 250, Visible = true },
                new GridColumn { FieldName = "Phone", Caption = "Phone", Width = 120, Visible = true },
                new GridColumn { FieldName = "Email", Caption = "Email", Width = 200, Visible = true },
                new GridColumn { FieldName = "IsActive", Caption = "Active", Width = 70, Visible = true }
            });
        }

        protected override async Task<IEnumerable<Customer>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<CustomerEditForm>();
            dialog.SalesService = _salesService;
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Customer();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Customer entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<CustomerEditForm>();
            dialog.SalesService = _salesService;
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
