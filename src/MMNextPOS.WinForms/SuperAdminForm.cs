using System;
using System.Drawing;
using System.Linq;
using System.Net.Mail;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Super admin console, commercial POS standard: gradient header,
    /// KPI strip (total / active / inactive tenants, administration
    /// log entries), touch-size (48px+) tabs, toolbars, fields and
    /// buttons, and coloured status badges in the grids. Tabs:
    /// administration (change-date) log viewer, security audit
    /// report, tenants / billing provisioning and system maintenance
    /// actions (clear cache, rebuild indexes, vacuum database). All
    /// colours come from <see cref="BrandTheme"/> so the 5 themes
    /// keep working; access gating and every service call are
    /// unchanged.
    /// </summary>
    public class SuperAdminForm : AsyncFormBase
    {
        private readonly ISuperAdminService _service;
        private readonly ITenantProvisioningService _provisioning;

        private TabControl _tabs = null!;
        private NativeLabel _kpiTotalTenants = null!;
        private NativeLabel _kpiActiveTenants = null!;
        private NativeLabel _kpiInactiveTenants = null!;
        private NativeLabel _kpiLogEntries = null!;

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

        private NativeButton _provisionButton = null!;
        private NativeButton _reissueButton = null!;
        private NativeButton _refreshTenantsButton = null!;
        private bool _busy;
        private int _logsVersion;
        private int _tenantsVersion;
        private int _auditVersion;

        /// <summary>
        /// One user action at a time: double-clicking Provision used
        /// to create two tenants, and double-clicking Re-issue
        /// invalidated the activation code just shown.
        /// </summary>
        private void SetBusy(bool busy)
        {
            _busy = busy;
            if (IsDisposed) return;
            foreach (var button in new[]
                     {
                         _logRefreshButton, _runAuditButton, _provisionButton,
                         _reissueButton, _refreshTenantsButton, _clearCacheButton,
                         _rebuildIndexesButton, _vacuumButton
                     })
            {
                if (button != null)
                    button.Enabled = !busy;
            }
            SetWaitCursor(busy);
        }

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
            Size = new Size(1180, 780);
            MinimumSize = new Size(960, 620);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = BrandTheme.Cream;
            ForeColor = BrandTheme.Text;

            var header = new GradientHeaderPanel
            {
                Dock = DockStyle.Top,
                Height = 88,
                Padding = new Padding(16, 12, 16, 12)
            };
            header.Controls.Add(new Label
            {
                Text = "Super Admin",
                Font = BrandTheme.TitleFont,
                ForeColor = BrandTheme.OnPrimary,
                BackColor = Color.Transparent,
                Dock = DockStyle.Top,
                AutoSize = true
            });
            header.Controls.Add(new Label
            {
                Text = "Administration log, security audit, tenants / billing and system maintenance",
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.Accent,
                BackColor = Color.Transparent,
                Dock = DockStyle.Bottom,
                AutoSize = true
            });

            var kpiRow = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 112,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(16, 10, 16, 4),
                BackColor = BrandTheme.Cream
            };
            for (var i = 0; i < 4; i++)
                kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            kpiRow.Controls.Add(KpiCard("Total Tenants", BrandTheme.Primary, out _kpiTotalTenants), 0, 0);
            kpiRow.Controls.Add(KpiCard("Active Tenants", BrandTheme.Accent, out _kpiActiveTenants), 1, 0);
            kpiRow.Controls.Add(KpiCard("Inactive Tenants", BrandTheme.Warning, out _kpiInactiveTenants), 2, 0);
            kpiRow.Controls.Add(KpiCard("Log Entries", BrandTheme.PrimaryDark, out _kpiLogEntries), 3, 0);

            _tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = BrandTheme.BodyStrongFont,
                ItemSize = new Size(210, CommercialListUi.TouchHeight),
                SizeMode = TabSizeMode.Fixed,
                Padding = new Point(16, 8)
            };

            _tabs.TabPages.Add(BuildLogTab());
            _tabs.TabPages.Add(BuildAuditTab());
            _tabs.TabPages.Add(BuildTenantsTab());
            _tabs.TabPages.Add(BuildMaintenanceTab());

            var tabsHost = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16, 6, 16, 14),
                BackColor = BrandTheme.Cream
            };
            tabsHost.Controls.Add(_tabs);

            Controls.Add(tabsHost);
            Controls.Add(kpiRow);
            Controls.Add(header);
        }

        private static CardPanel KpiCard(string title, Color accent, out NativeLabel valueLabel)
        {
            var card = BrandTheme.CreateKpiCard(title, accent, out valueLabel);
            valueLabel.Font = BrandTheme.TitleFont;
            valueLabel.Text = "—";
            return card;
        }

        private static TabPage NewTabPage(string title) => new(title)
        {
            BackColor = BrandTheme.Cream,
            ForeColor = BrandTheme.Text,
            Padding = new Padding(10)
        };

        private static NativeLabel ToolbarLabel(string text) => new()
        {
            Text = text,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            Size = new Size(64, CommercialListUi.TouchHeight),
            Font = BrandTheme.SmallStrongFont,
            ForeColor = BrandTheme.Text,
            BackColor = BrandTheme.Surface,
            TextAlign = ContentAlignment.MiddleRight,
            Margin = new Padding(8, 2, 2, 2)
        };

        private static NativeDateEdit ToolbarDateEdit()
        {
            var edit = new NativeDateEdit
            {
                Width = 170,
                Height = CommercialListUi.TouchHeight,
                Font = BrandTheme.BodyFont,
                Margin = new Padding(2, 2, 10, 2),
                Properties = { CalendarView = NativeCalendarView.Classic, NullDate = DateTime.MinValue }
            };
            BrandTheme.StyleInput(edit);
            return edit;
        }

        private static NativeButton ToolbarButton(string text, int width, bool primary)
        {
            var button = new NativeButton
            {
                Text = text,
                Width = width,
                Height = 52,
                Font = BrandTheme.TouchButtonFont,
                Margin = new Padding(4, 0, 4, 0)
            };
            if (primary)
                BrandTheme.StylePrimaryButton(button);
            else
                BrandTheme.StyleSecondaryButton(button);
            return button;
        }

        private static FlowLayoutPanel Toolbar() => new()
        {
            Dock = DockStyle.Top,
            Height = 64,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(6, 6, 6, 6),
            BackColor = BrandTheme.Surface
        };

        /// <summary>Status line as a tinted badge (success / warning / danger).</summary>
        private static void SetStatus(NativeLabel label, string text, Color accent)
        {
            label.Text = FormLocalizer.TranslateMessage(text);
            label.ForeColor = accent;
            label.BackColor = BrandTheme.Blend(accent, BrandTheme.Surface, 0.85);
        }

        private static NativeLabel StatusLabel(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            Font = BrandTheme.SmallStrongFont,
            ForeColor = BrandTheme.MutedText,
            BackColor = BrandTheme.Blend(BrandTheme.CreamAlt, BrandTheme.Surface, 0.5),
            Padding = new Padding(12, 6, 12, 6)
        };

        /// <summary>Badge colours for audit / log status values.</summary>
        private static void ValueBadge(DataGridViewCellStyle? style, string? value)
        {
            switch (value)
            {
                case "Pass":
                case "Info":
                case "Active":
                    CommercialListUi.Badge(style, BrandTheme.Primary, BrandTheme.PrimaryText);
                    break;
                case "Fail":
                case "Critical":
                case "Inactive":
                    CommercialListUi.Badge(style, BrandTheme.Danger, BrandTheme.DangerText);
                    break;
                case "Warning":
                    CommercialListUi.Badge(style, BrandTheme.Warning, BrandTheme.WarningText);
                    break;
                default:
                    CommercialListUi.Badge(style, BrandTheme.CreamAlt, BrandTheme.MutedText);
                    break;
            }
        }

        private TabPage BuildLogTab()
        {
            var page = NewTabPage("Administration Log");

            var toolbar = Toolbar();
            toolbar.Controls.Add(ToolbarLabel("From:"));
            _logFromEdit = ToolbarDateEdit();
            toolbar.Controls.Add(_logFromEdit);
            toolbar.Controls.Add(ToolbarLabel("To:"));
            _logToEdit = ToolbarDateEdit();
            toolbar.Controls.Add(_logToEdit);
            _logRefreshButton = ToolbarButton("Refresh", 150, primary: true);
            _logRefreshButton.Click += async (s, e) => await LoadLogsAsync();
            toolbar.Controls.Add(_logRefreshButton);

            _logGrid = NativeGridHelper.CreateListGrid();
            ConfigureLogColumns(_logGrid);
            _logGrid.CellFormatting += (s, e) =>
            {
                // RowIndex -1 is the header: never badge/rewrite it.
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 &&
                    e.ColumnIndex < _logGrid.Columns.Count &&
                    _logGrid.Columns[e.ColumnIndex].DataPropertyName == "Severity")
                    ValueBadge(e.CellStyle, e.Value?.ToString());
            };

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
                NativeGridHelper.TextColumn("Severity", "Severity", 90),
                NativeGridHelper.TextColumn("Description", "Description", 250),
                NativeGridHelper.TextColumn("IsSensitive", "Sensitive", 80)
            });
            NativeGridHelper.FinalizeColumns<SuperAdminLog>(grid);
        }

        private TabPage BuildAuditTab()
        {
            var page = NewTabPage("Security Audit");

            var toolbar = Toolbar();
            toolbar.Controls.Add(ToolbarLabel("From:"));
            _auditFromEdit = ToolbarDateEdit();
            toolbar.Controls.Add(_auditFromEdit);
            toolbar.Controls.Add(ToolbarLabel("To:"));
            _auditToEdit = ToolbarDateEdit();
            toolbar.Controls.Add(_auditToEdit);
            _runAuditButton = ToolbarButton("Run Audit", 170, primary: true);
            _runAuditButton.Click += async (s, e) => await RunSecurityAuditAsync();
            toolbar.Controls.Add(_runAuditButton);

            _auditGrid = NativeGridHelper.CreateListGrid();
            _auditGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("Category", "Category", 130),
                NativeGridHelper.TextColumn("Check", "Check", 180),
                NativeGridHelper.TextColumn("Status", "Status", 100),
                NativeGridHelper.TextColumn("Severity", "Severity", 100),
                NativeGridHelper.TextColumn("Details", "Details", 300),
                NativeGridHelper.TextColumn("Recommendation", "Recommendation", 250)
            });
            NativeGridHelper.FinalizeColumns<SecurityAuditResult>(_auditGrid);
            _auditGrid.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 ||
                    e.ColumnIndex >= _auditGrid.Columns.Count)
                    return;
                var property = _auditGrid.Columns[e.ColumnIndex].DataPropertyName;
                if (property == "Status" || property == "Severity")
                    ValueBadge(e.CellStyle, e.Value?.ToString());
            };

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
            var page = NewTabPage("Tenants / Billing");

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 280,
                BackColor = BrandTheme.Cream
            };
            split.Panel1.BackColor = BrandTheme.Cream;
            split.Panel1.Padding = new Padding(0, 0, 0, 8);
            split.Panel2.BackColor = BrandTheme.Cream;
            split.Panel2.Padding = new Padding(0, 8, 0, 0);

            _tenantGrid = NativeGridHelper.CreateListGrid();
            _tenantGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("Id", "Tenant ID", 80),
                NativeGridHelper.TextColumn("Code", "Code", 120),
                NativeGridHelper.TextColumn("Name", "Shop Name", 220),
                NativeGridHelper.TextColumn("City", "City", 120),
                NativeGridHelper.TextColumn("Phone", "Phone", 140),
                NativeGridHelper.TextColumn("Email", "Email", 200),
                NativeGridHelper.TextColumn("IsActive", "Active", 110)
            });
            NativeGridHelper.FinalizeColumns<Company>(_tenantGrid);
            _tenantGrid.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 ||
                    e.ColumnIndex >= _tenantGrid.Columns.Count ||
                    _tenantGrid.Columns[e.ColumnIndex].DataPropertyName != "IsActive")
                    return;
                var active = e.Value is bool value && value;
                e.Value = FormLocalizer.Translate(active ? "Active" : "Inactive");
                e.FormattingApplied = true;
                ValueBadge(e.CellStyle, active ? "Active" : "Inactive");
            };
            split.Panel1.Controls.Add(_tenantGrid);

            var formCard = new CardPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(18, 12, 18, 12)
            };
            var form = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                BackColor = BrandTheme.Surface,
                AutoScroll = true
            };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            NativeTextEdit AddField(int row, int col, string label, bool password = false, int maxLength = 150)
            {
                form.Controls.Add(new NativeLabel
                {
                    Text = label,
                    Dock = DockStyle.Fill,
                    AutoSizeMode = NativeLabelAutoSizeMode.None,
                    Font = BrandTheme.SmallStrongFont,
                    ForeColor = BrandTheme.Text,
                    BackColor = BrandTheme.Surface
                }, col, row);
                var edit = new NativeTextEdit
                {
                    Dock = DockStyle.Fill,
                    Height = CommercialListUi.TouchHeight,
                    Font = BrandTheme.BodyFont,
                    Margin = new Padding(2, 4, 10, 4),
                    Properties = { MaxLength = maxLength }
                };
                if (password)
                    edit.UseSystemPasswordChar = true;
                BrandTheme.StyleInput(edit);
                form.Controls.Add(edit, col + 1, row);
                form.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
                return edit;
            }

            _tenantCodeEdit = AddField(0, 0, "Company Code:", maxLength: 20);
            _tenantNameEdit = AddField(0, 2, "Shop Name:");
            _tenantAdminEdit = AddField(1, 0, "Admin Username:", maxLength: 50);
            _tenantPasswordEdit = AddField(1, 2, "Admin Password:", password: true, maxLength: 100);
            _tenantEmailEdit = AddField(2, 0, "Admin Email:", maxLength: 100);
            _tenantPhoneEdit = AddField(2, 2, "Phone:", maxLength: 20);
            _tenantCityEdit = AddField(3, 0, "City:", maxLength: 100);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = true,
                BackColor = BrandTheme.Surface,
                Padding = new Padding(0, 6, 0, 6)
            };
            _provisionButton = ToolbarButton("Provision Tenant", 210, primary: true);
            _provisionButton.Click += async (s, e) => await ProvisionTenantAsync();
            _reissueButton = ToolbarButton("Re-issue Activation Code", 260, primary: false);
            _reissueButton.Click += async (s, e) => await ReissueActivationCodeAsync();
            _refreshTenantsButton = ToolbarButton("Refresh List", 170, primary: false);
            _refreshTenantsButton.Click += async (s, e) => await LoadTenantsAsync();
            buttons.Controls.AddRange(new Control[] { _provisionButton, _reissueButton, _refreshTenantsButton });
            form.Controls.Add(buttons, 0, 4);
            form.SetColumnSpan(buttons, 4);
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));

            form.Controls.Add(new NativeLabel
            {
                Text = "Activation Code:",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = BrandTheme.SmallStrongFont,
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface
            }, 0, 5);
            _activationCodeEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Height = CommercialListUi.TouchHeight,
                Font = BrandTheme.SubtitleFont,
                ForeColor = BrandTheme.PrimaryText,
                Margin = new Padding(2, 4, 10, 4),
                ReadOnly = true
            };
            BrandTheme.StyleInput(_activationCodeEdit);
            _activationCodeEdit.ForeColor = BrandTheme.PrimaryText;
            form.Controls.Add(_activationCodeEdit, 1, 5);
            form.SetColumnSpan(_activationCodeEdit, 2);
            var copyButton = ToolbarButton("Copy", 130, primary: false);
            copyButton.Dock = DockStyle.Fill;
            copyButton.Click += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(_activationCodeEdit.Text))
                    return;
                try
                {
                    Clipboard.SetText(_activationCodeEdit.Text);
                }
                catch (Exception ex)
                {
                    // Clipboard can be locked by another app; that
                    // must not crash the console.
                    ShowError($"Failed to copy activation code: {ex.Message}");
                }
            };
            form.Controls.Add(copyButton, 3, 5);
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));

            _tenantStatusLabel = StatusLabel(
                "Activation code is shown once - copy it before leaving this page.");
            form.Controls.Add(_tenantStatusLabel, 0, 6);
            form.SetColumnSpan(_tenantStatusLabel, 4);
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

            formCard.Controls.Add(form);
            split.Panel2.Controls.Add(formCard);
            page.Controls.Add(split);
            return page;
        }

        private async Task LoadTenantsAsync()
        {
            var version = ++_tenantsVersion;
            try
            {
                var tenants = (await _provisioning.ListTenantsAsync(CancellationToken))
                    ?? Array.Empty<Company>();
                if (IsDisposed || version != _tenantsVersion) return;
                _tenantGrid.DataSource = new SortableBindingList<Company>(tenants);
                NativeGridHelper.BestFitColumns(_tenantGrid);
                var active = tenants.Count(tenant => tenant.IsActive);
                _kpiTotalTenants.Text = CommercialListUi.Count(tenants.Count);
                _kpiActiveTenants.Text = CommercialListUi.Count(active);
                _kpiInactiveTenants.Text = CommercialListUi.Count(tenants.Count - active);
            }
            catch (OperationCanceledException)
            {
                // Form closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (IsDisposed || version != _tenantsVersion) return;
                SetStatus(
                    _tenantStatusLabel,
                    $"Failed to load tenants: {ex.Message}",
                    BrandTheme.Danger);
            }
        }

        private async Task ProvisionTenantAsync()
        {
            if (_busy) return;
            if (string.IsNullOrWhiteSpace(_tenantCodeEdit.Text) ||
                string.IsNullOrWhiteSpace(_tenantNameEdit.Text) ||
                string.IsNullOrWhiteSpace(_tenantAdminEdit.Text) ||
                string.IsNullOrWhiteSpace(_tenantPasswordEdit.Text))
            {
                ShowError("Company code, shop name, admin username and password are required.");
                return;
            }
            if (_tenantCodeEdit.Text.Trim().Any(char.IsWhiteSpace) ||
                _tenantAdminEdit.Text.Trim().Any(char.IsWhiteSpace))
            {
                ShowError("Company code and admin username cannot contain spaces.");
                return;
            }
            if (_tenantPasswordEdit.Text.Length < 8)
            {
                ShowError("Admin password must be at least 8 characters.");
                return;
            }
            var email = _tenantEmailEdit.Text.Trim();
            if (email.Length > 0 &&
                (!MailAddress.TryCreate(email, out var parsed) ||
                 !string.Equals(parsed.Address, email, StringComparison.OrdinalIgnoreCase)))
            {
                ShowError("Admin email is not a valid email address.");
                return;
            }
            if (!ShowConfirm($"Provision tenant '{_tenantCodeEdit.Text.Trim().ToUpperInvariant()}'?"))
                return;

            SetBusy(true);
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
                if (IsDisposed) return;
                _activationCodeEdit.Text = result.ActivationCode;
                SetStatus(
                    _tenantStatusLabel,
                    $"Tenant {result.CompanyCode} (ID {result.TenantId}) provisioned. " +
                    $"Activation code expires {result.ActivationCodeExpiresAt:yyyy-MM-dd}. Copy it now - it is shown once.",
                    BrandTheme.Primary);
                _tenantPasswordEdit.Text = string.Empty;
                await LoadTenantsAsync();
            }
            catch (OperationCanceledException)
            {
                // Form closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                    ShowError($"Provisioning failed: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task ReissueActivationCodeAsync()
        {
            if (_busy) return;
            if (_tenantGrid.CurrentRow?.DataBoundItem is not Company tenant)
            {
                ShowError("Select a tenant in the list first.");
                return;
            }
            if (!ShowConfirm($"Issue a new activation code for tenant '{tenant.Code}'? " +
                             "The previous code will stop working."))
                return;

            SetBusy(true);
            try
            {
                var issue = await _provisioning.IssueActivationCodeAsync(tenant.Id, CancellationToken);
                if (IsDisposed) return;
                _activationCodeEdit.Text = issue.ActivationCode;
                SetStatus(
                    _tenantStatusLabel,
                    $"New activation code for {tenant.Code} expires {issue.ExpiresAt:yyyy-MM-dd}. Copy it now - it is shown once.",
                    BrandTheme.Primary);
            }
            catch (OperationCanceledException)
            {
                // Form closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                    ShowError($"Re-issue failed: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private TabPage BuildMaintenanceTab()
        {
            var page = NewTabPage("Maintenance");

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(24, 18, 24, 18),
                BackColor = BrandTheme.Cream
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _clearCacheButton = MaintenanceButton("Clear Cache", primary: false);
            _clearCacheButton.Click += async (s, e) => await RunMaintenanceAsync("Clear Cache", _service.ClearCacheAsync);
            layout.Controls.Add(MaintenanceCard(
                _clearCacheButton,
                "Clear cached lookup data so the next screens reload it from the database."), 0, 0);

            _rebuildIndexesButton = MaintenanceButton("Rebuild Indexes", primary: false);
            _rebuildIndexesButton.Click += async (s, e) => await RunMaintenanceAsync("Rebuild Indexes", _service.RebuildIndexesAsync);
            layout.Controls.Add(MaintenanceCard(
                _rebuildIndexesButton,
                "Rebuild database indexes to keep searches and reports fast."), 0, 1);

            _vacuumButton = MaintenanceButton("Vacuum Database", primary: true);
            _vacuumButton.Click += async (s, e) => await RunMaintenanceAsync("Vacuum Database", _service.VacuumDatabaseAsync);
            layout.Controls.Add(MaintenanceCard(
                _vacuumButton,
                "Optimize database tables and reclaim unused space."), 0, 2);

            _maintenanceStatusLabel = StatusLabel("Ready.");
            _maintenanceStatusLabel.Margin = new Padding(0, 12, 0, 0);
            layout.Controls.Add(_maintenanceStatusLabel, 0, 3);

            page.Controls.Add(layout);
            return page;
        }

        private static NativeButton MaintenanceButton(string text, bool primary)
        {
            var button = new NativeButton
            {
                Text = text,
                Dock = DockStyle.Fill,
                Height = 52,
                Font = BrandTheme.TouchButtonFont,
                Margin = new Padding(0, 8, 14, 8)
            };
            if (primary)
                BrandTheme.StylePrimaryButton(button);
            else
                BrandTheme.StyleSecondaryButton(button);
            return button;
        }

        private static CardPanel MaintenanceCard(NativeButton button, string hint)
        {
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 10),
                Padding = new Padding(18, 10, 18, 10)
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = BrandTheme.Surface
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 280));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.Controls.Add(button, 0, 0);
            layout.Controls.Add(new NativeLabel
            {
                Text = hint,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Surface
            }, 1, 0);
            card.Controls.Add(layout);
            return card;
        }

        /// <summary>
        /// Inclusive date range from the two pickers: an unset From is
        /// 30 days ago, an unset To is now, and a picked To day runs
        /// to the end of that day (previously midnight at its start,
        /// which excluded everything logged that day).
        /// </summary>
        private bool TryGetDateRange(
            NativeDateEdit fromEdit, NativeDateEdit toEdit,
            out DateTime fromDate, out DateTime toDate)
        {
            fromDate = fromEdit.DateTime == DateTime.MinValue
                ? DateTime.UtcNow.AddDays(-30)
                : fromEdit.DateTime.Date;
            toDate = toEdit.DateTime == DateTime.MinValue
                ? DateTime.UtcNow
                : toEdit.DateTime.Date.AddDays(1).AddTicks(-1);
            if (fromDate > toDate)
            {
                ShowError("The From date must not be after the To date.");
                return false;
            }
            return true;
        }

        private async Task LoadLogsAsync()
        {
            if (!TryGetDateRange(_logFromEdit, _logToEdit, out var fromDate, out var toDate))
                return;
            var version = ++_logsVersion;
            SetWaitCursor(true);
            try
            {
                var logs = (await _service.GetByDateRangeAsync(fromDate, toDate, CancellationToken))
                    ?? Enumerable.Empty<SuperAdminLog>();
                if (IsDisposed || version != _logsVersion) return;
                var list = logs.ToList();
                _logGrid.DataSource = new SortableBindingList<SuperAdminLog>(list);
                NativeGridHelper.BestFitColumns(_logGrid);
                _kpiLogEntries.Text = CommercialListUi.Count(list.Count);
            }
            catch (OperationCanceledException)
            {
                // Form closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (!IsDisposed && version == _logsVersion)
                    ShowError($"Failed to load administration log: {ex.Message}");
            }
            finally
            {
                if (!IsDisposed)
                    SetWaitCursor(false);
            }
        }

        private async Task RunSecurityAuditAsync()
        {
            if (_busy) return;
            if (!TryGetDateRange(_auditFromEdit, _auditToEdit, out var fromDate, out var toDate))
                return;
            var version = ++_auditVersion;
            SetBusy(true);
            try
            {
                var results = (await _service.GetSecurityAuditAsync(fromDate, toDate, CancellationToken))
                    ?? Enumerable.Empty<SecurityAuditResult>();
                if (IsDisposed || version != _auditVersion) return;
                _auditGrid.DataSource = new SortableBindingList<SecurityAuditResult>(results.ToList());
                NativeGridHelper.BestFitColumns(_auditGrid);
            }
            catch (OperationCanceledException)
            {
                // Form closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (!IsDisposed && version == _auditVersion)
                    ShowError($"Security audit failed: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task RunMaintenanceAsync(string actionName, Func<CancellationToken, Task<bool>> action)
        {
            if (_busy) return;
            if (!ShowConfirm($"Run '{actionName}' now?"))
                return;

            SetBusy(true);
            try
            {
                var ok = await action(CancellationToken);
                if (IsDisposed) return;
                SetStatus(
                    _maintenanceStatusLabel,
                    ok
                        ? $"{actionName}: completed successfully at {DateTime.Now:HH:mm:ss}."
                        : $"{actionName}: failed. See the administration log for details.",
                    ok ? BrandTheme.Primary : BrandTheme.Danger);
                ShowInfo(_maintenanceStatusLabel.Text);
            }
            catch (OperationCanceledException)
            {
                // Form closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                SetStatus(
                    _maintenanceStatusLabel,
                    $"{actionName}: error - {ex.Message}",
                    BrandTheme.Danger);
                ShowError($"{actionName} failed: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
            }
        }
    }
}
