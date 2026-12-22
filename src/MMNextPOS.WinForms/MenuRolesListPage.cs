using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// List page for role-to-menu permission mappings (completes the Menus module).
    /// </summary>
    public partial class MenuRolesListPage : ListPage<MenuRole, IMenuRoleService>
    {
        public MenuRolesListPage(IMenuRoleService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Menu Permissions";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "RoleId", HeaderText = "Role ID", Width = 90, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "MenuCode", HeaderText = "Menu Code", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "CanView", HeaderText = "View", Width = 70, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "CanCreate", HeaderText = "Create", Width = 70, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "CanEdit", HeaderText = "Edit", Width = 70, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "CanDelete", HeaderText = "Delete", Width = 70, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "CanExport", HeaderText = "Export", Width = 70, Visible = true }
            });
        }

        protected override async Task<IEnumerable<MenuRole>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<MenuRoleEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new MenuRole();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(MenuRole entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<MenuRoleEditForm>();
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
