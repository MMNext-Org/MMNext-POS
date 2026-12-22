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
    /// List page for Groups entity using the generic ListPage base class.
    /// </summary>
    public partial class GroupsListPage : ListPage<Group, IGroupService>
    {
        public GroupsListPage(IGroupService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Groups";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Code", HeaderText = "Code", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Name", HeaderText = "Name", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Description", HeaderText = "Description", Width = 250, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ParentGroupId", HeaderText = "Parent Group", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "DisplayOrder", HeaderText = "Display Order", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsActive", HeaderText = "Active", Width = 70, Visible = true }
            });
        }

        protected override async Task<IEnumerable<Group>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<GroupEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Group();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Group entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<GroupEditForm>();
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
