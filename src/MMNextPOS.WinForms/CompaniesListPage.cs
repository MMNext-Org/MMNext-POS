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
    /// List page for Companies entity using the generic ListPage base class.
    /// </summary>
    public partial class CompaniesListPage : ListPage<Company, ICompanyService>
    {
        public CompaniesListPage(ICompanyService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Companies";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Code", HeaderText = "Code", Width = 80, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Name", HeaderText = "Name", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "RegistrationNumber", HeaderText = "Reg. Number", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "TaxId", HeaderText = "Tax ID", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "City", HeaderText = "City", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Phone", HeaderText = "Phone", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Email", HeaderText = "Email", Width = 180, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsActive", HeaderText = "Active", Width = 70, Visible = true }
            });
        }

        protected override async Task<IEnumerable<Company>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<CompanyEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Company();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Company entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<CompanyEditForm>();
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
