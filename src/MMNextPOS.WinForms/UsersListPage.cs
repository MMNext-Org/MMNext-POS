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
    /// Commercial POS users page (Admin only in navigation): KPI header
    /// (users, active, PIN set, never logged in), status/PIN filters,
    /// last-login and PIN badges, plus the cashier Set PIN action.
    /// </summary>
    public partial class UsersListPage : ListPage<User, IUserService>
    {
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeComboBoxEdit _pinCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private bool _suppressFilterEvents;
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

        public UsersListPage(IUserService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Users";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            var setPinButton = AppendToolbarButton("🔑 Set PIN", async (s, e) => await OnSetPinAsync(), 150);
            setPinButton.ToolTip = "Set/clear the cashier PIN used for fast PIN login at the till";
            BrandTheme.StyleWarningButton(setPinButton);

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Active", "Inactive");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _pinCombo = CommercialListUi.AddFilterCombo(bar, "PIN", 190,
                "All", "PIN Set", "No PIN");
            _pinCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Users", BrandTheme.Primary),
                ("Active Users", BrandTheme.Accent),
                ("PIN Set", BrandTheme.Warning),
                ("Never Logged In", BrandTheme.Danger));
            _searchBox.Properties.NullValuePrompt = "🔍 Username / Full Name...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try
            {
                _statusCombo.SelectedIndex = 0;
                _pinCombo.SelectedIndex = 0;
            }
            finally { _suppressFilterEvents = false; }
            base.ClearFilters();
        }

        private async Task OnSetPinAsync()
        {
            if (_busy) return;
            var user = SelectedEntity;
            if (user == null)
            {
                ShowInfo("Please select a user first.");
                return;
            }
            if (!user.IsActive)
            {
                ShowError("Cannot set a PIN for an inactive user. Activate the user first.");
                return;
            }
            var auth = _serviceProvider.GetService<IPosAuthService>();
            if (auth == null)
            {
                ShowError("PIN service is not available.");
                return;
            }

            using var dialog = new PinPadDialog(user.Username);
            dialog.Text = FormLocalizer.Translate("Set PIN") + " — " + user.Username;
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (!string.Equals(dialog.Username, user.Username, StringComparison.OrdinalIgnoreCase))
            {
                ShowError("Username in the dialog must match the selected user.");
                return;
            }
            _busy = true;
            try
            {
                await auth.SetPinAsync(user.Id, dialog.Pin, CancellationToken);
                ShowInfo($"PIN set for {user.Username}. They can now use Cashier PIN Login.");
                await LoadAsync();
            }
            catch (OperationCanceledException)
            {
                // Page closing; nothing to show.
            }
            catch (Exception ex)
            {
                ShowError($"Failed to set PIN: {ex.Message}");
            }
            finally { _busy = false; }
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("Username", "Username", 150),
                CommercialListUi.TextColumn("FullName", "Full Name", 220),
                CommercialListUi.TextColumn("Email", "Email", 220),
                CommercialListUi.TextColumn("Phone", "Phone", 140),
                CommercialListUi.TextColumn("LastLoginAt", "Last Login", 170),
                CommercialListUi.TextColumn("PinHash", "PIN", 120),
                CommercialListUi.TextColumn("IsActive", "Status", 120)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _grid.Rows.Count ||
                e.ColumnIndex < 0 || e.ColumnIndex >= _grid.Columns.Count ||
                _grid.Rows[e.RowIndex].DataBoundItem is not User user) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "Username":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = BoldCellFont;
                    break;
                case "LastLoginAt":
                    e.Value = user.LastLoginAt.HasValue
                        ? user.LastLoginAt.Value.ToString("yyyy-MM-dd HH:mm")
                        : FormLocalizer.Translate("Never");
                    e.FormattingApplied = true;
                    if (!user.LastLoginAt.HasValue)
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                    else if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "PinHash":
                    // Badge only: the hash itself is never displayed.
                    var pinSet = !string.IsNullOrEmpty(user.PinHash);
                    e.Value = FormLocalizer.Translate(pinSet ? "PIN Set" : "No PIN");
                    e.FormattingApplied = true;
                    CommercialListUi.Badge(e.CellStyle,
                        pinSet ? BrandTheme.Primary : BrandTheme.CreamAlt,
                        pinSet ? BrandTheme.PrimaryDark : BrandTheme.MutedText);
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(user.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, user.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        protected override async Task<IEnumerable<User>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = ((await _service.GetAllAsync(cancellationToken))
                ?? Enumerable.Empty<User>()).ToList();

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(all.Count(u => u.IsActive));
                _kpiValues[2].Text = CommercialListUi.Count(
                    all.Count(u => !string.IsNullOrEmpty(u.PinHash)));
                _kpiValues[3].Text = CommercialListUi.Count(
                    all.Count(u => u.LastLoginAt == null));
            }

            // SelectedIndex, not Text: filter logic must not depend on
            // the (localized) display text of the combos.
            IEnumerable<User> filtered = all;
            if (_statusCombo.SelectedIndex == 1) filtered = filtered.Where(u => u.IsActive);
            else if (_statusCombo.SelectedIndex == 2) filtered = filtered.Where(u => !u.IsActive);
            if (_pinCombo.SelectedIndex == 1)
                filtered = filtered.Where(u => !string.IsNullOrEmpty(u.PinHash));
            else if (_pinCombo.SelectedIndex == 2)
                filtered = filtered.Where(u => string.IsNullOrEmpty(u.PinHash));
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
                using var dialog = _serviceProvider.GetRequiredService<UserEditForm>();
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    var entity = new User();
                    dialog.SaveEntityData(entity);
                    await _service.AddAsync(entity, CancellationToken);
                    await SyncRolesAsync(dialog, entity);
                    await LoadAsync();
                }
            }
            finally { _busy = false; }
        }

        protected override async Task OnEditAsync(User entity)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                using var dialog = _serviceProvider.GetRequiredService<UserEditForm>();
                dialog.LoadEntityData(entity);
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    dialog.SaveEntityData(entity);
                    if (!entity.IsActive && IsCurrentUser(entity.Id))
                        throw new InvalidOperationException(
                            "You cannot deactivate your own account while signed in.");
                    await _service.UpdateAsync(entity, CancellationToken);
                    await SyncRolesAsync(dialog, entity);
                    await LoadAsync();
                }
            }
            finally { _busy = false; }
        }

        /// <summary>
        /// Applies the role picker selection. Skipped when the picker
        /// never loaded, so a load failure cannot wipe assignments.
        /// </summary>
        private async Task SyncRolesAsync(UserEditForm dialog, User entity)
        {
            if (!dialog.RolesLoaded)
                return;
            var userRoles = _serviceProvider.GetService<IUserRoleService>();
            if (userRoles == null)
                throw new InvalidOperationException(
                    "User saved, but role assignment is not available.");

            var selected = dialog.SelectedRoleIds.ToHashSet();
            var existing = ((await userRoles.GetAllAsync(CancellationToken))
                ?? Enumerable.Empty<UserRole>())
                .Where(a => a.UserId == entity.Id)
                .ToList();

            foreach (var assignment in existing.Where(a => !selected.Contains(a.RoleId)))
                await userRoles.DeleteAsync(assignment.Id, CancellationToken);
            foreach (var roleId in selected.Where(id => existing.All(a => a.RoleId != id)))
            {
                await userRoles.AddAsync(
                    new UserRole { UserId = entity.Id, RoleId = roleId },
                    CancellationToken);
            }
        }

        private bool IsCurrentUser(int userId)
        {
            var session = _serviceProvider.GetService<IUserSession>();
            return session?.CurrentUser?.Id == userId;
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            if (IsCurrentUser(id))
                throw new InvalidOperationException(
                    "You cannot delete your own account while signed in.");
            await _service.DeleteAsync(id, cancellationToken);
        }

        /// <summary>
        /// The PIN column holds the PIN hash (only a badge is shown);
        /// the base CSV export writes raw cell values, so hide that
        /// column for the duration of the export.
        /// </summary>
        protected override async Task ExportCsvAsync()
        {
            var pinColumn = _grid.Columns
                .Cast<DataGridViewColumn>()
                .FirstOrDefault(c => c.DataPropertyName == "PinHash");
            if (pinColumn == null)
            {
                await base.ExportCsvAsync();
                return;
            }
            var wasVisible = pinColumn.Visible;
            pinColumn.Visible = false;
            try
            {
                await base.ExportCsvAsync();
            }
            finally
            {
                pinColumn.Visible = wasVisible;
            }
        }
    }
}
