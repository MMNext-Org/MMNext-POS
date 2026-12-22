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
    /// List page for Report Menus entity using the generic ListPage base class.
    /// </summary>
    public partial class ReportMenusListPage : ListPage<ReportMenus, IReportMenusService>
    {
        public ReportMenusListPage(IReportMenusService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Report Menus";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Code", HeaderText = "Code", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Name", HeaderText = "Name", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ParentCode", HeaderText = "Parent Code", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "FormName", HeaderText = "Form Name", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "AssemblyName", HeaderText = "Assembly", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IconName", HeaderText = "Icon", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "DisplayOrder", HeaderText = "Display Order", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsVisible", HeaderText = "Visible", Width = 70, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsReport", HeaderText = "Is Report", Width = 80, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ReportFileName", HeaderText = "Report File", Width = 150, Visible = true }
            });
        }

        protected override async Task<IEnumerable<ReportMenus>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<ReportMenuEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new ReportMenus();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(ReportMenus entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<ReportMenuEditForm>();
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
