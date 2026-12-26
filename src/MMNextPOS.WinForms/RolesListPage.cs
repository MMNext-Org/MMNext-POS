using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Commercial POS roles page (Admin only in navigation): KPI header
    /// (roles, active, inactive, built-in system roles), status filter
    /// and active/inactive badge.
    /// </summary>
    public partial class RolesListPage : ListPage<Role, IRoleService>
    {
        // Built-in role codes the shell navigation is gated on.
        private static readonly string[] SystemRoleCodes =
            { "Admin", "Manager", "Cashier", "Warehouse" };

        private NativeComboBoxEdit _statusCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private bool _suppressFilterEvents;

        public RolesListPage(IRoleService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Roles";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Active", "Inactive");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Roles", BrandTheme.Primary),
                ("Active Roles", BrandTheme.Accent),
                ("Inactive Roles", BrandTheme.Danger),
                ("System Roles", BrandTheme.Warning));
            _searchBox.Properties.NullValuePrompt = "🔍 Code / Role Name...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try { _statusCombo.SelectedIndex = 0; }
            finally { _suppressFilterEvents = false; }
            base.ClearFilters();
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("Code", "Code", 150),
                CommercialListUi.TextColumn("Name", "Role Name", 220),
                CommercialListUi.TextColumn("Description", "Description", 420),
                CommercialListUi.TextColumn("IsActive", "Status", 130)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Role role) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "Code":
                    // Built-in roles get a tinted code badge so they stand
                    // out from shop-defined roles at a glance.
                    if (IsSystemRole(role))
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Accent, BrandTheme.PrimaryDark);
                    else if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "Name":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(role.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, role.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        private static bool IsSystemRole(Role role) =>
            SystemRoleCodes.Contains(role.Code, StringComparer.OrdinalIgnoreCase);

        protected override async Task<IEnumerable<Role>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetAllAsync(cancellationToken)).ToList();

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(all.Count(r => r.IsActive));
                _kpiValues[2].Text = CommercialListUi.Count(all.Count(r => !r.IsActive));
                _kpiValues[3].Text = CommercialListUi.Count(all.Count(IsSystemRole));
            }

            IEnumerable<Role> filtered = all;
            if (_statusCombo.Text == "Active") filtered = filtered.Where(r => r.IsActive);
            else if (_statusCombo.Text == "Inactive") filtered = filtered.Where(r => !r.IsActive);
            return filtered.ToList();
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<RoleEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Role();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Role entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<RoleEditForm>();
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
