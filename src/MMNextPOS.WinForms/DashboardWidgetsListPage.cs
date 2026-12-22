using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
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
    /// List page for dashboard widgets using the generic ListPage base class.
    /// </summary>
    public partial class DashboardWidgetsListPage : ListPage<DashboardWidget, IDashboardService>
    {
        private readonly IUserSession _userSession;

        public DashboardWidgetsListPage(IDashboardService service, IUserSession userSession, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
        }

        protected override string GetPageTitle() => "Dashboard Widgets";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "DisplayName", HeaderText = "Widget", Width = 220, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "WidgetType", HeaderText = "Type", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "DataSource", HeaderText = "Data Source", Width = 130, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "TimeRange", HeaderText = "Time Range", Width = 110, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Size", HeaderText = "Size", Width = 90, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "DisplayOrder", HeaderText = "Order", Width = 70, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsVisible", HeaderText = "Visible", Width = 70, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsEnabled", HeaderText = "Enabled", Width = 70, Visible = true }
            });
        }

        protected override async Task<IEnumerable<DashboardWidget>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetActiveWidgetsAsync(_userSession.CurrentUser?.Id, null, cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<DashboardWidgetEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new DashboardWidget();
                dialog.SaveEntityData(entity);
                await _service.CreateWidgetAsync(entity, _userSession.CurrentUser?.Id ?? 0, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(DashboardWidget entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<DashboardWidgetEditForm>();
            dialog.LoadEntityData(entity);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                dialog.SaveEntityData(entity);
                await _service.UpdateWidgetAsync(entity, _userSession.CurrentUser?.Id ?? 0, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteWidgetAsync(id, _userSession.CurrentUser?.Id ?? 0, cancellationToken);
        }
    }
}
