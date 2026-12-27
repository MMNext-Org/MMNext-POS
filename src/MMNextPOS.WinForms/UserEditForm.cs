using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net.Mail;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public partial class UserEditForm : EditFormBase
    {
        private readonly ILocationService? _locationService;
        private readonly ICompanyService? _companyService;
        private readonly IRoleService? _roleService;
        private readonly IUserRoleService? _userRoleService;
        private readonly IUserSession? _userSession;

        private User _user = null!;
        private bool _isNew = true;
        private int? _originalLocationId;
        private int? _originalCompanyId;
        private bool _lookupsLoaded;
        private bool _clearingLookup;

        private NativeTextEdit _usernameEdit = null!;
        private NativeTextEdit _passwordEdit = null!;
        private NativeTextEdit _confirmPasswordEdit = null!;
        private NativeLabel _passwordLabel = null!;
        private NativeLabel _confirmPasswordLabel = null!;
        private NativeTextEdit _emailEdit = null!;
        private NativeTextEdit _fullNameEdit = null!;
        private NativeTextEdit _phoneEdit = null!;
        private NativeCheckEdit _isActiveCheck = null!;
        private NativeLookUpEdit _locationLookup = null!;
        private NativeLookUpEdit _companyLookup = null!;
        private CheckedListBox _roleCheckList = null!;
        private bool _wasAdmin;

        /// <summary>True once the role list loaded; only then may the
        /// caller sync role assignments from <see cref="SelectedRoleIds"/>.</summary>
        public bool RolesLoaded { get; private set; }

        public IReadOnlyList<int> SelectedRoleIds =>
            _roleCheckList.CheckedItems.Cast<Role>().Select(r => r.Id).ToList();

        public UserEditForm() : this(new User(), null, null, null, null, null) { }

        // Resolved from DI by UsersListPage: the lookup services fill the
        // Location/Company pickers (they previously had no data source,
        // so an existing id showed as raw text and saving cast that
        // string to int? and crashed), and the role services fill the
        // role picker (a new user previously got no role at all and
        // landed on an almost empty shell after login).
        public UserEditForm(
            ILocationService? locationService,
            ICompanyService? companyService,
            IRoleService? roleService,
            IUserRoleService? userRoleService,
            IUserSession? userSession)
            : this(new User(), locationService, companyService, roleService, userRoleService, userSession) { }

        public UserEditForm(User user) : this(user, null, null, null, null, null) { }

        private UserEditForm(
            User user,
            ILocationService? locationService,
            ICompanyService? companyService,
            IRoleService? roleService,
            IUserRoleService? userRoleService,
            IUserSession? userSession)
        {
            _locationService = locationService;
            _companyService = companyService;
            _roleService = roleService;
            _userRoleService = userRoleService;
            _userSession = userSession;
            _user = user ?? new User();
            _isNew = _user.Id == 0;

            InitializeComponent();
            LoadEntityData(_user);
            Load += async (s, e) => await LoadLookupsAsync();
        }

        private async Task LoadLookupsAsync()
        {
            try
            {
                if (_locationService != null)
                {
                    var locations = await _locationService.GetAllAsync(CancellationToken);
                    if (IsDisposed) return;
                    // SetDataSource re-applies the pending EditValue, so
                    // the user's current location stays selected.
                    _locationLookup.Properties.DataSource = locations.ToList();
                }
                if (_companyService != null)
                {
                    var companies = await _companyService.GetAllAsync(CancellationToken);
                    if (IsDisposed) return;
                    _companyLookup.Properties.DataSource = companies.ToList();
                }
                _lookupsLoaded = true;

                if (_roleService != null)
                {
                    var roles = (await _roleService.GetAllAsync(CancellationToken)
                        ?? Enumerable.Empty<Role>())
                        .Where(r => r.IsActive)
                        .OrderBy(r => r.Name)
                        .ToList();
                    if (IsDisposed) return;

                    var assignedIds = new HashSet<int>();
                    if (_user.Id > 0 && _userRoleService != null)
                    {
                        var assignments = await _userRoleService.GetAllAsync(CancellationToken)
                            ?? Enumerable.Empty<UserRole>();
                        if (IsDisposed) return;
                        assignedIds = assignments
                            .Where(a => a.UserId == _user.Id)
                            .Select(a => a.RoleId)
                            .ToHashSet();
                    }

                    _roleCheckList.Items.Clear();
                    foreach (var role in roles)
                    {
                        var index = _roleCheckList.Items.Add(role);
                        if (assignedIds.Contains(role.Id))
                            _roleCheckList.SetItemChecked(index, true);
                    }
                    _wasAdmin = roles.Any(r =>
                        assignedIds.Contains(r.Id) &&
                        string.Equals(r.Code, "Admin", StringComparison.OrdinalIgnoreCase));
                    RolesLoaded = true;
                }
                ValidateForm();
            }
            catch (OperationCanceledException)
            {
                // Form closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                    ShowError($"Failed to load locations/companies/roles: {ex.Message}");
            }
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New User" : "Edit User";
            Size = new Size(500, 550);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 11,
                Padding = new Padding(20)
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 10; i++)
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Username
            mainLayout.Controls.Add(CreateLabel("Username *:"), 0, 0);
            _usernameEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            _usernameEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_usernameEdit, 1, 0);

            // Password (always masked: edit mode previously cleared the
            // mask, showing a typed replacement password in plain text)
            _passwordLabel = CreateLabel(_isNew ? "Password *:" : "Password:");
            mainLayout.Controls.Add(_passwordLabel, 0, 1);
            _passwordEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100, PasswordChar = '*' } };
            _passwordEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_passwordEdit, 1, 1);

            // Confirm Password
            _confirmPasswordLabel = CreateLabel(_isNew ? "Confirm Password *:" : "Confirm Password:");
            mainLayout.Controls.Add(_confirmPasswordLabel, 0, 2);
            _confirmPasswordEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100, PasswordChar = '*' } };
            _confirmPasswordEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_confirmPasswordEdit, 1, 2);

            // Email
            mainLayout.Controls.Add(CreateLabel("Email *:"), 0, 3);
            _emailEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            _emailEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_emailEdit, 1, 3);

            // Full Name
            mainLayout.Controls.Add(CreateLabel("Full Name *:"), 0, 4);
            _fullNameEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 150 } };
            _fullNameEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_fullNameEdit, 1, 4);

            // Phone
            mainLayout.Controls.Add(CreateLabel("Phone:"), 0, 5);
            _phoneEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            _phoneEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_phoneEdit, 1, 5);

            // Is Active
            mainLayout.Controls.Add(CreateLabel("Active:"), 0, 6);
            _isActiveCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_isActiveCheck, 1, 6);

            // Location
            mainLayout.Controls.Add(CreateLabel("Location:"), 0, 7);
            _locationLookup = CreateLookup("Select location...");
            mainLayout.Controls.Add(_locationLookup, 1, 7);

            // Company
            mainLayout.Controls.Add(CreateLabel("Company:"), 0, 8);
            _companyLookup = CreateLookup("Select company...");
            mainLayout.Controls.Add(_companyLookup, 1, 8);

            // Roles
            mainLayout.Controls.Add(CreateLabel("Roles *:"), 0, 9);
            _roleCheckList = new CheckedListBox
            {
                Dock = DockStyle.Fill,
                CheckOnClick = true,
                DisplayMember = "Name",
                Font = BrandTheme.BodyFont,
                BackColor = BrandTheme.Surface,
                ForeColor = BrandTheme.Text
            };
            _roleCheckList.ItemCheck += (s, e) =>
            {
                // ItemCheck fires before the state flips.
                if (IsHandleCreated)
                    BeginInvoke(new Action(() => ValidateForm()));
            };
            mainLayout.Controls.Add(_roleCheckList, 1, 9);
            mainLayout.SetRowSpan(_roleCheckList, 2);

            ContentPanel.Controls.Add(mainLayout);
        }

        private NativeLookUpEdit CreateLookup(string nullText)
        {
            var lookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = nullText,
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = NativeBestFitMode.BestFitResizePopup,
                    SearchMode = NativeSearchMode.AutoFilter
                }
            };
            lookup.EditValueChanged += (s, e) =>
            {
                // Clearing the text must clear the pending value too,
                // otherwise the old id silently comes back on save.
                if (!_clearingLookup && string.IsNullOrWhiteSpace(lookup.Text))
                {
                    _clearingLookup = true;
                    try { lookup.EditValue = null; }
                    finally { _clearingLookup = false; }
                }
                ValidateForm();
            };
            return lookup;
        }

        protected override bool ValidateForm()
        {
            bool isValid = true;

            if (string.IsNullOrWhiteSpace(_usernameEdit.Text) ||
                _usernameEdit.Text.Trim().Any(char.IsWhiteSpace))
                isValid = false;

            var email = _emailEdit.Text.Trim();
            if (email.Length == 0 ||
                !MailAddress.TryCreate(email, out var parsed) ||
                !string.Equals(parsed.Address, email, StringComparison.OrdinalIgnoreCase))
                isValid = false;

            if (string.IsNullOrWhiteSpace(_fullNameEdit.Text))
                isValid = false;

            var phone = _phoneEdit.Text.Trim();
            if (phone.Length > 0 &&
                phone.Any(c => !char.IsDigit(c) && c != '+' && c != '-' && c != ' ' && c != '(' && c != ')'))
                isValid = false;

            // New user: password required. Edit: blank keeps the current
            // password, but a typed replacement must be long enough and
            // match its confirmation (previously unchecked on edit, and
            // the DI-created form wrongly demanded a password on edit).
            var password = _passwordEdit.Text;
            var confirm = _confirmPasswordEdit.Text;
            if (_isNew || password.Length > 0 || confirm.Length > 0)
            {
                if (password.Length < 6 || password != confirm)
                    isValid = false;
            }

            // At least one role, and an admin cannot strip their own
            // Admin role while signed in with it.
            if (RolesLoaded)
            {
                if (_roleCheckList.CheckedItems.Count == 0)
                    isValid = false;
                if (_wasAdmin &&
                    _userSession?.CurrentUser?.Id == _user.Id &&
                    !_roleCheckList.CheckedItems.Cast<Role>().Any(r =>
                        string.Equals(r.Code, "Admin", StringComparison.OrdinalIgnoreCase)))
                    isValid = false;
            }

            // Typed lookup text that matches no row must not save.
            if (_lookupsLoaded &&
                (!IsLookupSelectionValid(_locationLookup, _originalLocationId) ||
                 !IsLookupSelectionValid(_companyLookup, _originalCompanyId)))
                isValid = false;

            _okButton.Enabled = isValid;
            return isValid;
        }

        private static bool IsLookupSelectionValid(NativeLookUpEdit lookup, int? originalId) =>
            string.IsNullOrWhiteSpace(lookup.Text) ||
            lookup.SelectedItem != null ||
            // Existing id whose row is gone from the lookup list:
            // keep it rather than blocking every other edit.
            (originalId.HasValue &&
             int.TryParse(lookup.Text.Trim(), out var id) && id == originalId.Value);

        public override void LoadEntityData(object entity)
        {
            if (entity is not User user)
                throw new ArgumentException("Expected a User.", nameof(entity));
            // Resolved from DI in new-user state, then loaded with the
            // row to edit: adopt it so title/labels/validation match.
            _user = user;
            _isNew = user.Id == 0;
            _originalLocationId = user.LocationId;
            _originalCompanyId = user.CompanyId;
            Text = _isNew ? "New User" : "Edit User";
            _passwordLabel.Text = _isNew ? "Password *:" : "Password:";
            _confirmPasswordLabel.Text = _isNew ? "Confirm Password *:" : "Confirm Password:";

            _usernameEdit.Text = user.Username ?? string.Empty;
            _emailEdit.Text = user.Email ?? string.Empty;
            _fullNameEdit.Text = user.FullName ?? string.Empty;
            _phoneEdit.Text = user.Phone ?? string.Empty;
            _isActiveCheck.Checked = user.IsActive;

            _locationLookup.EditValue = user.LocationId;
            _companyLookup.EditValue = user.CompanyId;

            // Never show or carry over an existing password.
            _passwordEdit.Text = string.Empty;
            _confirmPasswordEdit.Text = string.Empty;

            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            if (entity is not User user)
                throw new ArgumentException("Expected a User.", nameof(entity));
            user.Username = _usernameEdit.Text.Trim();
            user.Email = _emailEdit.Text.Trim();
            user.FullName = _fullNameEdit.Text.Trim();
            user.Phone = string.IsNullOrWhiteSpace(_phoneEdit.Text) ? null : _phoneEdit.Text.Trim();
            user.IsActive = _isActiveCheck.Checked;
            user.LocationId = ReadLookupId(_locationLookup, _originalLocationId);
            user.CompanyId = ReadLookupId(_companyLookup, _originalCompanyId);

            if (_passwordEdit.Text.Length > 0)
            {
                // Hash the plain-text password before persisting (BCrypt, work factor 12).
                user.PasswordHash = MMNextPOS.Application.Services.UserService.HashPassword(_passwordEdit.Text);
            }
        }

        /// <summary>
        /// Reads a lookup id without assuming its runtime type: before
        /// the data source arrives the pending value round-trips as the
        /// typed text (a string), which the old direct (int?) cast
        /// crashed on. Unparseable text keeps the original id.
        /// </summary>
        private static int? ReadLookupId(NativeLookUpEdit lookup, int? originalId)
        {
            if (string.IsNullOrWhiteSpace(lookup.Text))
                return null;
            return lookup.EditValue switch
            {
                null => originalId,
                int id => id,
                long id => (int)id,
                string text when int.TryParse(text.Trim(), out var id) => id,
                _ => originalId
            };
        }

        private NativeLabel CreateLabel(string text)
        {
            return new NativeLabel
            {
                Text = text,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } },
                Padding = new Padding(0, 0, 10, 0)
            };
        }
    }
}
