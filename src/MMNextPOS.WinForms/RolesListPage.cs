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
        private List<Role> _loadedRoles = new();
        private bool _busy;
        private Font? _boldCellFont;
        private string? _boldCellFontFamily;

        // CellFormatting fires per cell per paint: allocating a Font
        // there leaks GDI handles. Cache one, keyed by family so a
        // language/font switch still picks the new family up.
        private Font BoldCellFont
        {
            get
            {
                if (_boldCellFont == null || _boldCellFontFamily != BrandTheme.FontFamily)
                {
                    _boldCellFont?.Dispose();
                    _boldCellFontFamily = BrandTheme.FontFamily;
                    _boldCellFont = new Font(_boldCellFontFamily, BrandTheme.BodySize, FontStyle.Bold);
                }
                return _boldCellFont;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _boldCellFont?.Dispose();
            base.Dispose(disposing);
        }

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
            if (e.RowIndex < 0 || e.RowIndex >= _grid.Rows.Count ||
                e.ColumnIndex < 0 || e.ColumnIndex >= _grid.Columns.Count ||
                _grid.Rows[e.RowIndex].DataBoundItem is not Role role) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "Code":
                    // Built-in roles get a tinted code badge so they stand
                    // out from shop-defined roles at a glance.
                    if (IsSystemRole(role))
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Accent, BrandTheme.PrimaryText);
                    else if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        e.CellStyle.Font = BoldCellFont;
                    }
                    break;
                case "Name":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = BoldCellFont;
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
            var all = ((await _service.GetAllAsync(cancellationToken))
                ?? Enumerable.Empty<Role>()).ToList();
            _loadedRoles = all;

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(all.Count(r => r.IsActive));
                _kpiValues[2].Text = CommercialListUi.Count(all.Count(r => !r.IsActive));
                _kpiValues[3].Text = CommercialListUi.Count(all.Count(IsSystemRole));
            }

            // SelectedIndex, not Text: filter logic must not depend on
            // the (localized) display text of the combo.
            IEnumerable<Role> filtered = all;
            if (_statusCombo.SelectedIndex == 1) filtered = filtered.Where(r => r.IsActive);
            else if (_statusCombo.SelectedIndex == 2) filtered = filtered.Where(r => !r.IsActive);
            return filtered.ToList();
        }

        protected override async Task OnNewAsync()
        {
            // Toolbar stays enabled during the save: a second click
            // would open a second dialog and can insert a duplicate.
            if (_busy) return;
            _busy = true;
            try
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
            finally { _busy = false; }
        }

        protected override async Task OnEditAsync(Role entity)
        {
            if (_busy) return;
            _busy = true;
            try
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
            finally { _busy = false; }
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            // Deleting a built-in role breaks every navigation /
            // permission gate that compares against its code.
            var role = _loadedRoles.FirstOrDefault(r => r.Id == id);
            if (role != null && IsSystemRole(role))
                throw new InvalidOperationException(
                    $"The built-in '{role.Code}' role cannot be deleted.");
            await _service.DeleteAsync(id, cancellationToken);
        }
    }
}
