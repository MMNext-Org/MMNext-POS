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
    /// List page for Suppliers entity using the generic ListPage base class.
    /// </summary>
    public partial class SuppliersListPage : ListPage<Supplier, ISupplierService>
    {
        private readonly IPurchaseService _purchaseService;

        public SuppliersListPage(ISupplierService service, IPurchaseService purchaseService, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
        }

        /// <summary>
        /// Adds the "Import CSV" toolbar button (Admin/Manager only - controlled by MainForm).
        /// Opens the bulk supplier import dialog and reloads the grid on success.
        /// </summary>
        public void AddImportButton()
        {
            AppendToolbarButton("Import CSV", async (s, e) => await OpenImportDialogAsync());
        }

        private async Task OpenImportDialogAsync()
        {
            using var dialog = new SupplierImportDialog(_service);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                await LoadAsync();
            }
        }

        protected override string GetPageTitle() => "Suppliers";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Code", HeaderText = "Code", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Name", HeaderText = "Name", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ContactPerson", HeaderText = "Contact Person", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Phone", HeaderText = "Phone", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Email", HeaderText = "Email", Width = 180, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "City", HeaderText = "City", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "CreditLimit", HeaderText = "Credit Limit", Width = 120, Visible = true, DefaultCellStyle = { Format = "c2" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "PaymentTermDays", HeaderText = "Payment Terms (Days)", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsActive", HeaderText = "Active", Width = 70, Visible = true }
            });
        }

        protected override async Task<IEnumerable<Supplier>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<SupplierEditForm>();
            dialog.PurchaseService = _purchaseService;
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Supplier();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Supplier entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<SupplierEditForm>();
            dialog.PurchaseService = _purchaseService;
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
