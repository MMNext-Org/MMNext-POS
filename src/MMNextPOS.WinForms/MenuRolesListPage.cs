using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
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

        protected override void ConfigureColumns(GridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new GridColumn { FieldName = "Id", Caption = "ID", Width = 60, Visible = true },
                new GridColumn { FieldName = "RoleId", Caption = "Role ID", Width = 90, Visible = true },
                new GridColumn { FieldName = "MenuCode", Caption = "Menu Code", Width = 150, Visible = true },
                new GridColumn { FieldName = "CanView", Caption = "View", Width = 70, Visible = true },
                new GridColumn { FieldName = "CanCreate", Caption = "Create", Width = 70, Visible = true },
                new GridColumn { FieldName = "CanEdit", Caption = "Edit", Width = 70, Visible = true },
                new GridColumn { FieldName = "CanDelete", Caption = "Delete", Width = 70, Visible = true },
                new GridColumn { FieldName = "CanExport", Caption = "Export", Width = 70, Visible = true }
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
