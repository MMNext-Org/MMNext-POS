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
            var user = SelectedEntity;
            if (user == null)
            {
                ShowInfo("Please select a user first.");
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
            try
            {
                await auth.SetPinAsync(user.Id, dialog.Pin, CancellationToken);
                ShowInfo($"PIN set for {user.Username}. They can now use Cashier PIN Login.");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                ShowError($"Failed to set PIN: {ex.Message}");
            }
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
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not User user) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "Username":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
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
            var all = (await _service.GetAllAsync(cancellationToken)).ToList();

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(all.Count(u => u.IsActive));
                _kpiValues[2].Text = CommercialListUi.Count(
                    all.Count(u => !string.IsNullOrEmpty(u.PinHash)));
                _kpiValues[3].Text = CommercialListUi.Count(
                    all.Count(u => u.LastLoginAt == null));
            }

            IEnumerable<User> filtered = all;
            if (_statusCombo.Text == "Active") filtered = filtered.Where(u => u.IsActive);
            else if (_statusCombo.Text == "Inactive") filtered = filtered.Where(u => !u.IsActive);
            if (_pinCombo.Text == "PIN Set")
                filtered = filtered.Where(u => !string.IsNullOrEmpty(u.PinHash));
            else if (_pinCombo.Text == "No PIN")
                filtered = filtered.Where(u => string.IsNullOrEmpty(u.PinHash));
            return filtered.ToList();
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<UserEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new User();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(User entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<UserEditForm>();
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
