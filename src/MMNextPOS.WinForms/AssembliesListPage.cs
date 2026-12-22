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
    /// List page for Assemblies entity using the IInventoryService.
    /// </summary>
    public partial class AssembliesListPage : ListPage<Assembly, IInventoryService>
    {
        public AssembliesListPage(IInventoryService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Assemblies (BOM)";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "AssemblyNo", HeaderText = "Assembly #", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "OutputProductId", HeaderText = "Output Product", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "OutputQuantity", HeaderText = "Qty", Width = 80, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "AssemblyDate", HeaderText = "Date", Width = 120, Visible = true, DefaultCellStyle = { Format = "g" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "TotalCost", HeaderText = "Total Cost", Width = 120, Visible = true, DefaultCellStyle = { Format = "c2" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "LocationId", HeaderText = "Location", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Status", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Notes", HeaderText = "Notes", Width = 200, Visible = true }
            });
        }

        protected override async Task<IEnumerable<Assembly>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAssembliesAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = new AssemblyEditForm(new Assembly());
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Assembly();
                dialog.SaveEntityData(entity);
                await _service.AddAssemblyAsync(entity, dialog.GetDetails(), CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Assembly entity)
        {
            var details = await _service.GetAssemblyDetailsAsync(entity.Id, CancellationToken);
            using var dialog = new AssemblyEditForm(entity, details);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                dialog.SaveEntityData(entity);
                await _service.UpdateAssemblyAsync(entity, dialog.GetDetails(), CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteAssemblyAsync(id, cancellationToken);
        }
    }
}
