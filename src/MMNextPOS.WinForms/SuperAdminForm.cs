using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Super admin console: administration (change-date) log viewer, security
    /// audit report and system maintenance actions (clear cache, rebuild
    /// indexes, vacuum database).
    /// </summary>
    public class SuperAdminForm : AsyncFormBase
    {
        private readonly ISuperAdminService _service;
        private readonly ITenantProvisioningService _provisioning;

        private TabControl _tabs = null!;

        // Log tab
        private NativeDateEdit _logFromEdit = null!;
        private NativeDateEdit _logToEdit = null!;
        private NativeButton _logRefreshButton = null!;
        private DataGridView _logGrid = null!;

        // Security audit tab
        private NativeDateEdit _auditFromEdit = null!;
        private NativeDateEdit _auditToEdit = null!;
        private NativeButton _runAuditButton = null!;
        private DataGridView _auditGrid = null!;

        // Tenants / billing tab
        private DataGridView _tenantGrid = null!;
        private NativeTextEdit _tenantCodeEdit = null!;
        private NativeTextEdit _tenantNameEdit = null!;
        private NativeTextEdit _tenantAdminEdit = null!;
        private NativeTextEdit _tenantPasswordEdit = null!;
        private NativeTextEdit _tenantEmailEdit = null!;
        private NativeTextEdit _tenantPhoneEdit = null!;
        private NativeTextEdit _tenantCityEdit = null!;
        private NativeTextEdit _activationCodeEdit = null!;
        private NativeLabel _tenantStatusLabel = null!;

        // Maintenance tab
        private NativeButton _clearCacheButton = null!;
        private NativeButton _rebuildIndexesButton = null!;
        private NativeButton _vacuumButton = null!;
        private NativeLabel _maintenanceStatusLabel = null!;

        public SuperAdminForm(ISuperAdminService service, ITenantProvisioningService provisioning)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _provisioning = provisioning ?? throw new ArgumentNullException(nameof(provisioning));

            InitializeComponent();
            _ = LoadLogsAsync();
            _ = LoadTenantsAsync();
        }

        private void InitializeComponent()
        {
            Text = "Super Admin";
            Size = new Size(1100, 700);
            MinimumSize = new Size(900, 560);
            StartPosition = FormStartPosition.CenterParent;

            _tabs = new TabControl { Dock = DockStyle.Fill };

            _tabs.TabPages.Add(BuildLogTab());
            _tabs.TabPages.Add(BuildAuditTab());
            _tabs.TabPages.Add(BuildTenantsTab());
            _tabs.TabPages.Add(BuildMaintenanceTab());

            Controls.Add(_tabs);
        }

        private TabPage BuildLogTab()
        {
            var page = new TabPage("Administration Log");

            var toolbar = new NativePanel
            {
                Dock = DockStyle.Top,
                Height = 52,
                BorderStyle = BorderStyle.None
            };
            toolbar.Controls.Add(new NativeLabel { Text = "From:", Location = new Point(10, 16) });
            _logFromEdit = new NativeDateEdit { Location = new Point(55, 13), Width = 120, Properties = { CalendarView = NativeCalendarView.Classic, NullDate = DateTime.MinValue } };
            toolbar.Controls.Add(_logFromEdit);
            toolbar.Controls.Add(new NativeLabel { Text = "To:", Location = new Point(185, 16) });
            _logToEdit = new NativeDateEdit { Location = new Point(215, 13), Width = 120, Properties = { CalendarView = NativeCalendarView.Classic, NullDate = DateTime.MinValue } };
            toolbar.Controls.Add(_logToEdit);
            _logRefreshButton = new NativeButton { Text = "Refresh", Width = 90, Height = 48, Location = new Point(350, 11) };
            _logRefreshButton.Click += async (s, e) => await LoadLogsAsync();
            toolbar.Controls.Add(_logRefreshButton);

            _logGrid = NativeGridHelper.CreateListGrid();
            ConfigureLogColumns(_logGrid);

            page.Controls.Add(_logGrid);
            page.Controls.Add(toolbar);
            return page;
        }

        private static void ConfigureLogColumns(DataGridView grid)
        {
            grid.Columns.Clear();
            grid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("Id", "ID", 50),
                NativeGridHelper.TextColumn("CreatedAt", "Timestamp", 130),
                NativeGridHelper.TextColumn("Module", "Module", 90),
                NativeGridHelper.TextColumn("Action", "Action", 110),
                NativeGridHelper.TextColumn("EntityType", "Entity", 110),
                NativeGridHelper.TextColumn("EntityId", "Entity ID", 70),
                NativeGridHelper.TextColumn("PerformedBy", "Performed By", 120),
                NativeGridHelper.TextColumn("IpAddress", "IP Address", 110),
                NativeGridHelper.TextColumn("Severity", "Severity", 80),
                NativeGridHelper.TextColumn("Description", "Description", 250),
                NativeGridHelper.TextColumn("IsSensitive", "Sensitive", 70)
            });
            NativeGridHelper.FinalizeColumns<SuperAdminLog>(grid);
        }

        private TabPage BuildAuditTab()
        {
            var page = new TabPage("Security Audit");

            var toolbar = new NativePanel
            {
                Dock = DockStyle.Top,
                Height = 52,
                BorderStyle = BorderStyle.None
            };
            toolbar.Controls.Add(new NativeLabel { Text = "From:", Location = new Point(10, 16) });
            _auditFromEdit = new NativeDateEdit { Location = new Point(55, 13), Width = 120, Properties = { CalendarView = NativeCalendarView.Classic, NullDate = DateTime.MinValue } };
            toolbar.Controls.Add(_auditFromEdit);
            toolbar.Controls.Add(new NativeLabel { Text = "To:", Location = new Point(185, 16) });
            _auditToEdit = new NativeDateEdit { Location = new Point(215, 13), Width = 120, Properties = { CalendarView = NativeCalendarView.Classic, NullDate = DateTime.MinValue } };
            toolbar.Controls.Add(_auditToEdit);
            _runAuditButton = new NativeButton { Text = "Run Audit", Width = 100, Height = 48, Location = new Point(350, 11) };
            _runAuditButton.Click += async (s, e) => await RunSecurityAuditAsync();
            toolbar.Controls.Add(_runAuditButton);

            _auditGrid = NativeGridHelper.CreateListGrid();
            _auditGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("Category", "Category", 130),
                NativeGridHelper.TextColumn("Check", "Check", 180),
                NativeGridHelper.TextColumn("Status", "Status", 80),
                NativeGridHelper.TextColumn("Severity", "Severity", 80),
                NativeGridHelper.TextColumn("Details", "Details", 300),
                NativeGridHelper.TextColumn("Recommendation", "Recommendation", 250)
            });
            NativeGridHelper.FinalizeColumns<SecurityAuditResult>(_auditGrid);

            page.Controls.Add(_auditGrid);
            page.Controls.Add(toolbar);
            return page;
        }


        /// <summary>
        /// Billing/provisioning foundation: tenant list, provision a new
        /// tenant (seed data + admin + one-time activation code), and
        /// re-issue an activation code for an existing tenant. The plain
        /// activation code is shown once here; only its hash is stored.
        /// </summary>
        private TabPage BuildTenantsTab()
        {
            var page = new TabPage("Tenants / Billing");

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 300
            };

            _tenantGrid = NativeGridHelper.CreateListGrid();
            _tenantGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("Id", "Tenant ID", 80),
                NativeGridHelper.TextColumn("Code", "Code", 120),
                NativeGridHelper.TextColumn("Name", "Shop Name", 220),
                NativeGridHelper.TextColumn("City", "City", 120),
                NativeGridHelper.TextColumn("Phone", "Phone", 140),
                NativeGridHelper.TextColumn("Email", "Email", 200),
                NativeGridHelper.TextColumn("IsActive", "Active", 70)
            });
            NativeGridHelper.FinalizeColumns<Company>(_tenantGrid);
            split.Panel1.Controls.Add(_tenantGrid);

            var form = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                Padding = new Padding(16),
                AutoScroll = true
            };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            NativeTextEdit AddField(int row, int col, string label, bool password = false)
            {
                form.Controls.Add(new NativeLabel { Text = label, Dock = DockStyle.Fill }, col, row);
                var edit = new NativeTextEdit { Dock = DockStyle.Fill, Height = 28 };
                if (password)
                    edit.UseSystemPasswordChar = true;
                form.Controls.Add(edit, col + 1, row);
                form.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
                return edit;
            }

            _tenantCodeEdit = AddField(0, 0, "Company Code:");
            _tenantNameEdit = AddField(0, 2, "Shop Name:");
            _tenantAdminEdit = AddField(1, 0, "Admin Username:");
            _tenantPasswordEdit = AddField(1, 2, "Admin Password:", password: true);
            _tenantEmailEdit = AddField(2, 0, "Admin Email:");
            _tenantPhoneEdit = AddField(2, 2, "Phone:");
            _tenantCityEdit = AddField(3, 0, "City:");

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, Height = 40 };
            var provisionButton = new NativeButton { Text = "Provision Tenant", Width = 150, Height = 48 };
            provisionButton.Click += async (s, e) => await ProvisionTenantAsync();
            var reissueButton = new NativeButton { Text = "Re-issue Activation Code", Width = 200, Height = 48 };
            reissueButton.Click += async (s, e) => await ReissueActivationCodeAsync();
            var refreshButton = new NativeButton { Text = "Refresh List", Width = 120, Height = 48 };
            refreshButton.Click += async (s, e) => await LoadTenantsAsync();
            buttons.Controls.AddRange(new Control[] { provisionButton, reissueButton, refreshButton });
            form.Controls.Add(buttons, 0, 4);
            form.SetColumnSpan(buttons, 4);
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

            form.Controls.Add(new NativeLabel { Text = "Activation Code:", Dock = DockStyle.Fill }, 0, 5);
            _activationCodeEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Height = 28,
                ReadOnly = true
            };
            form.Controls.Add(_activationCodeEdit, 1, 5);
            form.SetColumnSpan(_activationCodeEdit, 2);
            var copyButton = new NativeButton { Text = "Copy", Width = 90, Height = 48 };
            copyButton.Click += (s, e) =>
            {
                if (!string.IsNullOrWhiteSpace(_activationCodeEdit.Text))
                    Clipboard.SetText(_activationCodeEdit.Text);
            };
            form.Controls.Add(copyButton, 3, 5);
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));

            _tenantStatusLabel = new NativeLabel
            {
                Text = "Activation code is shown once - copy it before leaving this page.",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            form.Controls.Add(_tenantStatusLabel, 0, 6);
            form.SetColumnSpan(_tenantStatusLabel, 4);

            split.Panel2.Controls.Add(form);
            page.Controls.Add(split);
            return page;
        }

        private async Task LoadTenantsAsync()
        {
            try
            {
                var tenants = await _provisioning.ListTenantsAsync(CancellationToken);
                _tenantGrid.DataSource = new SortableBindingList<Company>(tenants);
                NativeGridHelper.BestFitColumns(_tenantGrid);
            }
            catch (Exception ex)
            {
                _tenantStatusLabel.Text = $"Failed to load tenants: {ex.Message}";
            }
        }

        private async Task ProvisionTenantAsync()
        {
            if (string.IsNullOrWhiteSpace(_tenantCodeEdit.Text) ||
                string.IsNullOrWhiteSpace(_tenantNameEdit.Text) ||
                string.IsNullOrWhiteSpace(_tenantAdminEdit.Text) ||
                string.IsNullOrWhiteSpace(_tenantPasswordEdit.Text))
            {
                ShowError("Company code, shop name, admin username and password are required.");
                return;
            }
            if (!ShowConfirm($"Provision tenant '{_tenantCodeEdit.Text.Trim().ToUpperInvariant()}'?"))
                return;

            SetWaitCursor(true);
            try
            {
                var result = await _provisioning.ProvisionAsync(new TenantProvisioningRequest(
                    _tenantCodeEdit.Text.Trim(),
                    _tenantNameEdit.Text.Trim(),
                    _tenantAdminEdit.Text.Trim(),
                    _tenantPasswordEdit.Text,
                    string.IsNullOrWhiteSpace(_tenantEmailEdit.Text) ? null : _tenantEmailEdit.Text.Trim(),
                    null,
                    string.IsNullOrWhiteSpace(_tenantPhoneEdit.Text) ? null : _tenantPhoneEdit.Text.Trim(),
                    string.IsNullOrWhiteSpace(_tenantCityEdit.Text) ? null : _tenantCityEdit.Text.Trim()),
                    CancellationToken);
                _activationCodeEdit.Text = result.ActivationCode;
                _tenantStatusLabel.Text =
                    $"Tenant {result.CompanyCode} (ID {result.TenantId}) provisioned. " +
                    $"Activation code expires {result.ActivationCodeExpiresAt:yyyy-MM-dd}. Copy it now - it is shown once.";
                _tenantPasswordEdit.Text = string.Empty;
                await LoadTenantsAsync();
            }
            catch (Exception ex)
            {
                ShowError($"Provisioning failed: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task ReissueActivationCodeAsync()
        {
            if (_tenantGrid.CurrentRow?.DataBoundItem is not Company tenant)
            {
                ShowError("Select a tenant in the list first.");
                return;
            }
            if (!ShowConfirm($"Issue a new activation code for tenant '{tenant.Code}'?"))
                return;

            SetWaitCursor(true);
            try
            {
                var issue = await _provisioning.IssueActivationCodeAsync(tenant.Id, CancellationToken);
                _activationCodeEdit.Text = issue.ActivationCode;
                _tenantStatusLabel.Text =
                    $"New activation code for {tenant.Code} expires {issue.ExpiresAt:yyyy-MM-dd}. Copy it now - it is shown once.";
            }
            catch (Exception ex)
            {
                ShowError($"Re-issue failed: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private TabPage BuildMaintenanceTab()
        {
            var page = new TabPage("Maintenance");

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                Padding = new Padding(30)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _clearCacheButton = new NativeButton { Text = "Clear Cache", Dock = DockStyle.Fill, Height = 48 };
            _clearCacheButton.Click += async (s, e) => await RunMaintenanceAsync("Clear Cache", _service.ClearCacheAsync);
            layout.Controls.Add(_clearCacheButton, 0, 0);

            _rebuildIndexesButton = new NativeButton { Text = "Rebuild Indexes", Dock = DockStyle.Fill, Height = 48 };
            _rebuildIndexesButton.Click += async (s, e) => await RunMaintenanceAsync("Rebuild Indexes", _service.RebuildIndexesAsync);
            layout.Controls.Add(_rebuildIndexesButton, 0, 1);

            _vacuumButton = new NativeButton { Text = "Vacuum Database", Dock = DockStyle.Fill, Height = 48 };
            _vacuumButton.Click += async (s, e) => await RunMaintenanceAsync("Vacuum Database", _service.VacuumDatabaseAsync);
            layout.Controls.Add(_vacuumButton, 0, 2);

            _maintenanceStatusLabel = new NativeLabel
            {
                Text = "Ready.",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            layout.Controls.Add(_maintenanceStatusLabel, 0, 4);

            page.Controls.Add(layout);
            return page;
        }

        private async Task LoadLogsAsync()
        {
            SetWaitCursor(true);
            try
            {
                var fromDate = _logFromEdit.DateTime == DateTime.MinValue ? DateTime.UtcNow.AddDays(-30) : _logFromEdit.DateTime;
                var toDate = _logToEdit.DateTime == DateTime.MinValue ? DateTime.UtcNow : _logToEdit.DateTime;

                var logs = await _service.GetByDateRangeAsync(fromDate, toDate, CancellationToken);
                _logGrid.DataSource = new SortableBindingList<SuperAdminLog>(logs);
                NativeGridHelper.BestFitColumns(_logGrid);
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load administration log: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task RunSecurityAuditAsync()
        {
            SetWaitCursor(true);
            try
            {
                var fromDate = _auditFromEdit.DateTime == DateTime.MinValue ? DateTime.UtcNow.AddDays(-30) : _auditFromEdit.DateTime;
                var toDate = _auditToEdit.DateTime == DateTime.MinValue ? DateTime.UtcNow : _auditToEdit.DateTime;

                var results = await _service.GetSecurityAuditAsync(fromDate, toDate, CancellationToken);
                _auditGrid.DataSource = new SortableBindingList<SecurityAuditResult>(results);
                NativeGridHelper.BestFitColumns(_auditGrid);
            }
            catch (Exception ex)
            {
                ShowError($"Security audit failed: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task RunMaintenanceAsync(string actionName, Func<CancellationToken, Task<bool>> action)
        {
            if (!ShowConfirm($"Run '{actionName}' now?"))
                return;

            SetWaitCursor(true);
            try
            {
                var ok = await action(CancellationToken);
                _maintenanceStatusLabel.Text = ok
                    ? $"{actionName}: completed successfully at {DateTime.Now:HH:mm:ss}."
                    : $"{actionName}: failed. See the administration log for details.";
                ShowInfo(_maintenanceStatusLabel.Text);
            }
            catch (Exception ex)
            {
                _maintenanceStatusLabel.Text = $"{actionName}: error - {ex.Message}";
                ShowError($"{actionName} failed: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }
    }
}
