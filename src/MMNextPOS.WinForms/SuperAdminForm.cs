using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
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

        private TabControl _tabs = null!;

        // Log tab
        private DateEdit _logFromEdit = null!;
        private DateEdit _logToEdit = null!;
        private SimpleButton _logRefreshButton = null!;
        private DataGridView _logGrid = null!;

        // Security audit tab
        private DateEdit _auditFromEdit = null!;
        private DateEdit _auditToEdit = null!;
        private SimpleButton _runAuditButton = null!;
        private DataGridView _auditGrid = null!;

        // Maintenance tab
        private SimpleButton _clearCacheButton = null!;
        private SimpleButton _rebuildIndexesButton = null!;
        private SimpleButton _vacuumButton = null!;
        private LabelControl _maintenanceStatusLabel = null!;

        public SuperAdminForm(ISuperAdminService service)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));

            InitializeComponent();
            _ = LoadLogsAsync();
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
            _tabs.TabPages.Add(BuildMaintenanceTab());

            Controls.Add(_tabs);
        }

        private TabPage BuildLogTab()
        {
            var page = new TabPage("Administration Log");

            var toolbar = new PanelControl
            {
                Dock = DockStyle.Top,
                Height = 52,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
            };
            toolbar.Controls.Add(new LabelControl { Text = "From:", Location = new Point(10, 16) });
            _logFromEdit = new DateEdit { Location = new Point(55, 13), Width = 120, Properties = { CalendarView = DevExpress.XtraEditors.Repository.CalendarView.Classic, NullDate = DateTime.MinValue } };
            toolbar.Controls.Add(_logFromEdit);
            toolbar.Controls.Add(new LabelControl { Text = "To:", Location = new Point(185, 16) });
            _logToEdit = new DateEdit { Location = new Point(215, 13), Width = 120, Properties = { CalendarView = DevExpress.XtraEditors.Repository.CalendarView.Classic, NullDate = DateTime.MinValue } };
            toolbar.Controls.Add(_logToEdit);
            _logRefreshButton = new SimpleButton { Text = "Refresh", Width = 90, Height = 30, Location = new Point(350, 11) };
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

            var toolbar = new PanelControl
            {
                Dock = DockStyle.Top,
                Height = 52,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
            };
            toolbar.Controls.Add(new LabelControl { Text = "From:", Location = new Point(10, 16) });
            _auditFromEdit = new DateEdit { Location = new Point(55, 13), Width = 120, Properties = { CalendarView = DevExpress.XtraEditors.Repository.CalendarView.Classic, NullDate = DateTime.MinValue } };
            toolbar.Controls.Add(_auditFromEdit);
            toolbar.Controls.Add(new LabelControl { Text = "To:", Location = new Point(185, 16) });
            _auditToEdit = new DateEdit { Location = new Point(215, 13), Width = 120, Properties = { CalendarView = DevExpress.XtraEditors.Repository.CalendarView.Classic, NullDate = DateTime.MinValue } };
            toolbar.Controls.Add(_auditToEdit);
            _runAuditButton = new SimpleButton { Text = "Run Audit", Width = 100, Height = 30, Location = new Point(350, 11) };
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

            _clearCacheButton = new SimpleButton { Text = "Clear Cache", Dock = DockStyle.Fill, Height = 36 };
            _clearCacheButton.Click += async (s, e) => await RunMaintenanceAsync("Clear Cache", _service.ClearCacheAsync);
            layout.Controls.Add(_clearCacheButton, 0, 0);

            _rebuildIndexesButton = new SimpleButton { Text = "Rebuild Indexes", Dock = DockStyle.Fill, Height = 36 };
            _rebuildIndexesButton.Click += async (s, e) => await RunMaintenanceAsync("Rebuild Indexes", _service.RebuildIndexesAsync);
            layout.Controls.Add(_rebuildIndexesButton, 0, 1);

            _vacuumButton = new SimpleButton { Text = "Vacuum Database", Dock = DockStyle.Fill, Height = 36 };
            _vacuumButton.Click += async (s, e) => await RunMaintenanceAsync("Vacuum Database", _service.VacuumDatabaseAsync);
            layout.Controls.Add(_vacuumButton, 0, 2);

            _maintenanceStatusLabel = new LabelControl
            {
                Text = "Ready.",
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None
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
