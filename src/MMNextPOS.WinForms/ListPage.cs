using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Base class for list pages with search, refresh, new, edit, delete, export CSV, paging, and advanced filtering.
    /// T must be an entity with an Id property.
    /// </summary>
    /// <typeparam name="T">Entity type that inherits from EntityBase</typeparam>
    /// <typeparam name="TService">Service type that provides CRUD operations</typeparam>
    public abstract class ListPage<T, TService> : AsyncFormBase
        where T : EntityBase
        where TService : class
    {
        protected readonly TService _service;
        protected readonly IServiceProvider _serviceProvider;

        // Native DataGridView (was DevExpress GridControl/GridView). Derived pages
        // configure it via ConfigureColumns(DataGridView) and read the selection
        // via SelectedEntity instead of GridView.FocusedRowHandle/GetRow().
        protected DataGridView _grid = null!;
        private EmptyStatePanel _emptyStateLabel = null!;
        protected NativeTextEdit _searchBox = null!;
        protected NativeButton _refreshButton = null!;
        protected NativeButton _newButton = null!;
        protected NativeButton _editButton = null!;
        protected NativeButton _deleteButton = null!;
        protected NativeButton _exportButton = null!;
        protected NativeLabel _statusLabel = null!;
        protected NativeLabel _pageInfoLabel = null!;

        // Advanced filter controls
        protected NativeDateEdit _dateFromEdit = null!;
        protected NativeDateEdit _dateToEdit = null!;
        protected NativeComboBoxEdit _statusFilter = null!;
        protected NativeButton _advancedFilterButton = null!;
        protected Panel _advancedFilterPanel = null!;
        protected bool _isAdvancedFilterExpanded = false;
        private bool _deleteExportAllowed = true;

        // Toolbar hosting the standard action buttons (Search/Refresh/New/Edit/Delete/Export/Filters).
        // Derived pages may append module-specific buttons (e.g. Import CSV) via AppendToolbarButton().
        protected Panel _toolbar = null!;

        // Filter state
        protected DateTime? _filterDateFrom = null;
        protected DateTime? _filterDateTo = null;
        protected string _filterStatus = string.Empty;
        protected string _searchText = string.Empty;

        // Search debounce timer (avoids hitting DB on every keystroke)
        private System.Windows.Forms.Timer _searchDebounceTimer = null!;
        // Ensures data auto-loads only once on first show.
        private bool _hasLoadedOnce = false;

        // Paging
        protected int _currentPage = 1;
        protected int _pageSize = 25;
        protected int _totalCount = 0;

        protected ListPage(TService service, IServiceProvider serviceProvider)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));

            InitializeComponent();
        }

        protected virtual void InitializeComponent()
        {
            this.Text = GetPageTitle();
            this.Size = new Size(1200, 800);
            this.MinimumSize = new Size(1000, 600);
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = BrandTheme.Cream;
            this.ForeColor = BrandTheme.Text;

            // Initialize controls
            _searchBox = new NativeTextEdit
            {
                Width = 380,
                Height = 48,
                Margin = new Padding(4, 2, 12, 2),
                Font = BrandTheme.InputFont,
                Properties = { NullValuePrompt = "🔍 Search..." }
            };
            BrandTheme.StyleInput(_searchBox);
            _searchBox.EditValueChanged += (s, e) =>
            {
                _searchText = _searchBox.Text;
                _searchDebounceTimer.Stop();
                _searchDebounceTimer.Start();
            };

            _refreshButton = new NativeButton
            {
                Text = "↻ Refresh",
                Width = 142,
                Height = 48,
                Font = BrandTheme.TouchButtonFont
            };
            BrandTheme.StyleSecondaryButton(_refreshButton);
            _refreshButton.Margin = new Padding(4, 2, 4, 2);
            _refreshButton.Click += async (s, e) => await LoadAsync();

            _newButton = new NativeButton
            {
                Text = "＋ New",
                Width = 130,
                Height = 48,
                Font = BrandTheme.TouchButtonFont
            };
            BrandTheme.StylePrimaryButton(_newButton);
            _newButton.Margin = new Padding(4, 2, 4, 2);
            _newButton.Click += async (s, e) => await RunNewEditAsync(OnNewAsync);

            _editButton = new NativeButton
            {
                Text = "✎ Edit",
                Width = 130,
                Height = 48,
                Font = BrandTheme.TouchButtonFont,
                Enabled = false
            };
            BrandTheme.StyleSecondaryButton(_editButton);
            _editButton.Margin = new Padding(4, 2, 4, 2);
            _editButton.Click += async (s, e) => await RunNewEditAsync(OnEditAsync);

            _deleteButton = new NativeButton
            {
                Text = "🗑 Delete",
                Width = 142,
                Height = 48,
                Font = BrandTheme.TouchButtonFont,
                Enabled = false
            };
            BrandTheme.StyleDangerOutlineButton(_deleteButton);
            _deleteButton.Margin = new Padding(4, 2, 4, 2);
            _deleteButton.Click += async (s, e) => await OnDeleteAsync();

            _exportButton = new NativeButton
            {
                Text = "⬇ Export CSV",
                Width = 172,
                Height = 48,
                Font = BrandTheme.TouchButtonFont
            };
            BrandTheme.StyleSecondaryButton(_exportButton);
            _exportButton.Margin = new Padding(4, 2, 4, 2);
            _exportButton.Click += async (s, e) => await ExportCsvAsync();

            // Advanced filter button
            _advancedFilterButton = new NativeButton
            {
                Text = "▼ Filters",
                Width = 152,
                Height = 48,
                Font = BrandTheme.TouchButtonFont
            };
            BrandTheme.StyleGhostButton(_advancedFilterButton);
            _advancedFilterButton.Margin = new Padding(4, 2, 4, 2);
            _advancedFilterButton.Click += (s, e) => ToggleAdvancedFilter();

            // Toolbar – wrapping FlowLayoutPanel so buttons never overlap or clip off-screen.
            var toolbarFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = true,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(14, 10, 14, 10),
                BackColor = BrandTheme.Surface
            };
            toolbarFlow.Controls.Add(new NativeLabel
            {
                Text = "Search:",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(84, 48),
                Font = BrandTheme.SmallStrongFont,
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                TextAlign = ContentAlignment.MiddleLeft
            });
            toolbarFlow.Controls.Add(_searchBox);
            toolbarFlow.Controls.Add(_refreshButton);
            // Pages whose New/Edit/Delete are not real operations (e.g. Sales,
            // where New Sale / Void Sale are the real actions) hide them.
            _newButton.Visible = ShowNewButton;
            _editButton.Visible = ShowEditButton;
            _deleteButton.Visible = ShowDeleteButton;
            toolbarFlow.Controls.Add(_newButton);
            toolbarFlow.Controls.Add(_editButton);
            toolbarFlow.Controls.Add(_deleteButton);
            toolbarFlow.Controls.Add(_exportButton);
            toolbarFlow.Controls.Add(_advancedFilterButton);

            var toolbar = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            _toolbar = toolbar;
            toolbar.Controls.Add(toolbarFlow);

            // Debounce timer for search (250ms).
            _searchDebounceTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _searchDebounceTimer.Tick += async (s, e) =>
            {
                _searchDebounceTimer.Stop();
                await FilterAsync();
            };

            // Advanced Filter Panel (initially hidden)
            _advancedFilterPanel = new CardPanel
            {
                Dock = DockStyle.Top,
                Height = 0,
                Margin = new Padding(0, 0, 0, 8),
                Visible = false
            };
            _advancedFilterPanel.Padding = new Padding(10);

            var filterLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 2,
                Padding = new Padding(10)
            };
            filterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            filterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            filterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            filterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            filterLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            filterLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));

            // Date From
            filterLayout.Controls.Add(new NativeLabel { Text = "Date From:", Dock = DockStyle.Fill, AutoSizeMode = NativeLabelAutoSizeMode.None, Font = BrandTheme.SmallStrongFont, ForeColor = BrandTheme.Text, BackColor = BrandTheme.Surface, Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } } }, 0, 0);
            _dateFromEdit = new NativeDateEdit
            {
                Dock = DockStyle.Fill,
                Properties = { AutoHeight = false, CalendarView = NativeCalendarView.Classic, NullDate = DateTime.MinValue }
            };
            _dateFromEdit.EditValueChanged += (s, e) => { _filterDateFrom = _dateFromEdit.DateTime == DateTime.MinValue ? null : _dateFromEdit.DateTime; };
            BrandTheme.StyleInput(_dateFromEdit);
            filterLayout.Controls.Add(_dateFromEdit, 1, 0);

            // Date To
            filterLayout.Controls.Add(new NativeLabel { Text = "Date To:", Dock = DockStyle.Fill, AutoSizeMode = NativeLabelAutoSizeMode.None, Font = BrandTheme.SmallStrongFont, ForeColor = BrandTheme.Text, BackColor = BrandTheme.Surface, Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } } }, 2, 0);
            _dateToEdit = new NativeDateEdit
            {
                Dock = DockStyle.Fill,
                Properties = { AutoHeight = false, CalendarView = NativeCalendarView.Classic, NullDate = DateTime.MinValue }
            };
            _dateToEdit.EditValueChanged += (s, e) => { _filterDateTo = _dateToEdit.DateTime == DateTime.MinValue ? null : _dateToEdit.DateTime; };
            BrandTheme.StyleInput(_dateToEdit);
            filterLayout.Controls.Add(_dateToEdit, 3, 0);

            // Status Filter
            filterLayout.Controls.Add(new NativeLabel { Text = "Status:", Dock = DockStyle.Fill, AutoSizeMode = NativeLabelAutoSizeMode.None, Font = BrandTheme.SmallStrongFont, ForeColor = BrandTheme.Text, BackColor = BrandTheme.Surface, Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } } }, 0, 1);
            _statusFilter = new NativeComboBoxEdit
            {
                Dock = DockStyle.Fill,
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            _statusFilter.Properties.Items.AddRange(new[] { "All", "Active", "Inactive", "Draft", "Hold", "Received", "Cancelled", "Completed", "Voided" });
            _statusFilter.SelectedIndex = 0;
            _statusFilter.EditValueChanged += (s, e) => { _filterStatus = _statusFilter.Text == "All" ? string.Empty : _statusFilter.Text; };
            BrandTheme.StyleInput(_statusFilter);
            filterLayout.Controls.Add(_statusFilter, 1, 1);

            // Clear Filters Button
            var clearFiltersButton = new NativeButton
            {
                Text = "Clear Filters",
                Dock = DockStyle.Fill,
                Height = 48,
                Font = BrandTheme.TouchButtonFont
            };
            BrandTheme.StyleGhostButton(clearFiltersButton);
            clearFiltersButton.Click += (s, e) => ClearFilters();
            filterLayout.Controls.Add(clearFiltersButton, 3, 1);

            _advancedFilterPanel.Controls.Add(filterLayout);

            // Grid (native DataGridView: read-only, single full-row select,
            // alternating rows - see NativeGridHelper for DevExpress parity notes)
            _grid = NativeGridHelper.CreateListGrid();
            _grid.SelectionChanged += OnSelectionChanged;
            _grid.CellDoubleClick += async (s, e) =>
            {
                if (e.RowIndex >= 0 && ShowEditButton) await RunNewEditAsync(OnEditAsync);
            };

            // Empty state overlay (illustration + message), shown when
            // a load returns no rows.
            _emptyStateLabel = new EmptyStatePanel(
                "No records yet.\nUse New to add the first one, or clear the filters.")
            {
                Dock = DockStyle.Fill,
                Visible = false
            };
            _grid.Controls.Add(_emptyStateLabel);

            // Status bar
            _statusLabel = new NativeLabel
            {
                Text = "Ready",
                Dock = DockStyle.Bottom,
                Height = 32,
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.MutedText,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Padding = new Padding(6, 0, 0, 0)
            };

            // Layout
            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(4)
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Toolbar - auto height for wrapping buttons
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0)); // Advanced filter panel (dynamic height)
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

            var gridCard = new CardPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(10, 10, 10, 10)
            };
            gridCard.Controls.Add(_grid);

            mainLayout.Controls.Add(toolbar, 0, 0);
            mainLayout.Controls.Add(_advancedFilterPanel, 0, 1);
            mainLayout.Controls.Add(gridCard, 0, 2);
            mainLayout.Controls.Add(_statusLabel, 0, 3);
            Controls.Add(mainLayout);
        }

        /// <summary>
        /// Role gate for Delete/Export (e.g. Cashier/Warehouse on
        /// Products/Customers): hides both buttons and blocks the actions
        /// even if invoked programmatically.
        /// </summary>
        public void SetDeleteExportAllowed(bool allowed)
        {
            _deleteExportAllowed = allowed;
            if (_deleteButton != null)
            {
                _deleteButton.Visible = allowed && ShowDeleteButton;
                _deleteButton.Enabled = allowed && SelectedEntity != null;
            }
            if (_exportButton != null)
            {
                _exportButton.Visible = allowed;
                _exportButton.Enabled = allowed;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Auto-load data on first show so embedded pages (TopLevel = false) that
            // never fire OnShown populate automatically when navigated to.
            if (!_hasLoadedOnce)
            {
                _hasLoadedOnce = true;
                _ = LoadAsync();
            }
        }

        protected abstract string GetPageTitle();

        /// <summary>
        /// Appends an action button to the right of the standard toolbar buttons.
        /// Returns the created button so callers can wire their own click handler.
        /// </summary>
        public NativeButton AppendToolbarButton(string text, EventHandler onClick, int width = 150)
        {
            var button = new NativeButton
            {
                Text = text,
                // Callers sized widths for the old 11pt body font; the
                // 12.5pt bold button font needs a little more room.
                Width = width + 16,
                Height = 48,
                Font = BrandTheme.TouchButtonFont,
                Margin = new Padding(4, 2, 4, 2)
            };
            BrandTheme.StyleSecondaryButton(button);
            button.Click += onClick;
            var flow = _toolbar.Controls.OfType<FlowLayoutPanel>().FirstOrDefault();
            flow?.Controls.Add(button);
            return button;
        }

        /// <summary>
        /// Adds the page's columns to the grid (called on every load, after binding).
        /// Use DataGridViewTextBoxColumn { DataPropertyName, HeaderText, Width, Visible }
        /// and DefaultCellStyle.Format for number/date formats. Bool columns are
        /// converted to check-box columns by NativeGridHelper.FinalizeColumns.
        /// </summary>
        protected abstract void ConfigureColumns(DataGridView view);

        /// <summary>The currently selected entity, or null when no row is selected.
        /// Replaces GridView.GetRow(GridView.FocusedRowHandle) as T.</summary>
        protected T? SelectedEntity => _grid?.CurrentRow?.DataBoundItem as T;

        public virtual async Task LoadAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                SetWaitCursor(true);
                if (_statusLabel != null) _statusLabel.Text = "Loading…";
                if (_refreshButton != null) _refreshButton.Enabled = false;
                var items = await GetFilteredItemsAsync(cancellationToken);
                // SortableBindingList restores DevExpress header-click sorting,
                // which a plain List<T> data source does not provide.
                var bindingList = new SortableBindingList<T>(items ?? Enumerable.Empty<T>());
                _grid.DataSource = bindingList;
                ConfigureColumns(_grid);
                NativeGridHelper.FinalizeColumns<T>(_grid);
                NativeGridHelper.BestFitColumns(_grid);
                UpdateStatusBar(bindingList.Count);
                _emptyStateLabel.Visible = bindingList.Count == 0;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load data: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
                if (_refreshButton != null) _refreshButton.Enabled = true;
            }
        }

        protected virtual async Task<IEnumerable<T>> GetFilteredItemsAsync(CancellationToken cancellationToken)
        {
            var items = await GetItemsAsync(cancellationToken);
            return ApplyFilters(items);
        }

        protected abstract Task<IEnumerable<T>> GetItemsAsync(CancellationToken cancellationToken);

        protected virtual IEnumerable<T> ApplyFilters(IEnumerable<T> items)
        {
            if (items == null) return Enumerable.Empty<T>();

            var filtered = items.AsQueryable();

            // Apply search text filter
            if (!string.IsNullOrWhiteSpace(_searchText))
            {
                filtered = ApplySearchFilter(filtered, _searchText);
            }

            // Apply date range filter
            if (_filterDateFrom.HasValue)
            {
                filtered = ApplyDateFromFilter(filtered, _filterDateFrom.Value);
            }
            if (_filterDateTo.HasValue)
            {
                filtered = ApplyDateToFilter(filtered, _filterDateTo.Value);
            }

            // Apply status filter
            if (!string.IsNullOrEmpty(_filterStatus))
            {
                filtered = ApplyStatusFilter(filtered, _filterStatus);
            }

            return filtered.ToList();
        }

        // String properties searched by the generic filter, cached per entity
        // type. Credential-like fields are excluded so search cannot be used
        // to probe password hashes / tokens that the grid never shows.
        private static readonly PropertyInfo[] SearchableProperties = typeof(T)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType == typeof(string) && p.CanRead
                && p.GetIndexParameters().Length == 0
                && !p.Name.Contains("Password", StringComparison.OrdinalIgnoreCase)
                && !p.Name.Contains("Hash", StringComparison.OrdinalIgnoreCase)
                && !p.Name.Contains("Token", StringComparison.OrdinalIgnoreCase)
                && !p.Name.Contains("Secret", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        protected virtual IQueryable<T> ApplySearchFilter(IQueryable<T> query, string searchText)
        {
            // Generic search so the search box works on every list page, not
            // only the pages that override this (previously just Products):
            // case-insensitive substring match on Id and every string field
            // (name, code, invoice no, status, notes, ...). Pages may still
            // override for entity-specific search.
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var keyword = searchText.Trim();
            // Items are already materialized by GetItemsAsync; filter in
            // memory so reflection over the entity's string fields works.
            return query.AsEnumerable().Where(item =>
                item.Id.ToString().Contains(keyword)
                || SearchableProperties.Any(p =>
                    p.GetValue(item) is string value
                    && value.Contains(keyword, StringComparison.OrdinalIgnoreCase))).AsQueryable();
        }

        protected virtual IQueryable<T> ApplyDateFromFilter(IQueryable<T> query, DateTime dateFrom)
        {
            // Override in derived class for entity-specific date filtering
            return query;
        }

        protected virtual IQueryable<T> ApplyDateToFilter(IQueryable<T> query, DateTime dateTo)
        {
            // Override in derived class for entity-specific date filtering
            return query;
        }

        protected virtual IQueryable<T> ApplyStatusFilter(IQueryable<T> query, string status)
        {
            // Override in derived class for entity-specific status filtering
            return query;
        }

        protected virtual async Task FilterAsync()
        {
            await LoadAsync();
        }

        /// <summary>Set false on pages where New is not a real operation.</summary>
        protected virtual bool ShowNewButton => true;

        /// <summary>Set false on pages where Edit is not a real operation.</summary>
        protected virtual bool ShowEditButton => true;

        /// <summary>Set false on pages where Delete is not a real operation.</summary>
        protected virtual bool ShowDeleteButton => true;

        /// <summary>
        /// Runs a New/Edit action with the standard error handling. A save
        /// failure used to escape the async-void click handler as an
        /// unhandled exception on most list pages; now RunAsync shows the
        /// error and the list reloads, discarding any in-memory edits the
        /// failed save had already applied to the grid's entity.
        /// </summary>
        private async Task RunNewEditAsync(Func<Task> action)
        {
            await RunAsync(async ct =>
            {
                try
                {
                    await action();
                }
                catch
                {
                    await LoadAsync();
                    throw;
                }
            });
        }

        protected virtual Task OnNewAsync()
        {
            // Override in derived class
            return Task.CompletedTask;
        }

        protected virtual async Task OnEditAsync()
        {
            var entity = SelectedEntity;
            if (entity != null)
            {
                await OnEditAsync(entity);
            }
        }

        protected abstract Task OnEditAsync(T entity);

        protected virtual async Task OnDeleteAsync()
        {
            if (!_deleteExportAllowed) return;
            var entity = SelectedEntity;
            if (entity != null)
            {
                if (ShowConfirm($"Delete {GetEntityName()} '{entity.Id}'?"))
                {
                    await RunAsync(async ct =>
                    {
                        await DeleteAsync(entity.Id, ct);
                        await LoadAsync();
                    });
                }
            }
        }

        protected abstract Task DeleteAsync(int id, CancellationToken cancellationToken);

        protected virtual async Task ExportCsvAsync()
        {
            if (!_deleteExportAllowed) return;
            if (_grid.Rows.Count == 0)
            {
                ShowInfo("No data to export.");
                return;
            }

            using var dialog = new SaveFileDialog
            {
                Filter = "CSV Files (*.csv)|*.csv",
                FileName = $"{GetEntityName()}_{DateTime.Now:yyyyMMdd}.csv"
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                SetWaitCursor(true);
                var lines = new List<string>();
                var columns = _grid.Columns.Cast<DataGridViewColumn>()
                    .Where(c => c.Visible)
                    .OrderBy(c => c.DisplayIndex)
                    .ToList();

                // Header
                lines.Add(string.Join(",", columns.Select(c => $"\"{c.HeaderText.Replace("\"", "\"\"")}\"")));

                // Data rows, in displayed (possibly sorted) order, raw values as before
                foreach (DataGridViewRow row in _grid.Rows)
                {
                    if (row.IsNewRow) continue;

                    var values = columns.Select(c =>
                    {
                        var str = row.Cells[c.Index].Value?.ToString() ?? string.Empty;
                        return $"\"{str.Replace("\"", "\"\"")}\"";
                    });
                    lines.Add(string.Join(",", values));
                }

                await File.WriteAllLinesAsync(dialog.FileName, lines);
                ShowInfo($"Exported to {dialog.FileName}");
            }
            catch (Exception ex)
            {
                ShowError($"Export failed: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        protected virtual void OnSelectionChanged(object? sender, EventArgs e)
        {
            var hasRow = SelectedEntity != null;
            if (_editButton != null) _editButton.Enabled = hasRow;
            if (_deleteButton != null) _deleteButton.Enabled = hasRow && _deleteExportAllowed;
        }

        protected virtual string GetEntityName() => typeof(T).Name;

        protected virtual void UpdateStatusBar(int count = 0)
        {
            var text = $"Showing {count} record(s)";
            var translator = _serviceProvider.GetService(typeof(MMNextPOS.Application.Services.ITranslationService))
                as MMNextPOS.Application.Services.ITranslationService;
            if (translator != null && translator.TryGetText("ShowingRecords", out var localized))
            {
                text = localized.Contains("{0}") ? string.Format(localized, count) : localized;
            }
            _statusLabel.Text = text;
        }

        // Advanced Filter Methods
        protected virtual void ToggleAdvancedFilter()
        {
            _isAdvancedFilterExpanded = !_isAdvancedFilterExpanded;
            _advancedFilterPanel.Visible = _isAdvancedFilterExpanded;

            // Find the TableLayoutPanel row for advanced filter panel
            var mainLayout = Controls.OfType<TableLayoutPanel>().FirstOrDefault();
            if (mainLayout != null && mainLayout.RowCount > 1)
            {
                if (_isAdvancedFilterExpanded)
                {
                    mainLayout.RowStyles[1] = new RowStyle(SizeType.Absolute, 132);
                    _advancedFilterButton.Text = "▲ Filters";
                }
                else
                {
                    mainLayout.RowStyles[1] = new RowStyle(SizeType.Absolute, 0);
                    _advancedFilterButton.Text = "▼ Filters";
                }
            }
        }

        protected virtual void ClearFilters()
        {
            _searchText = string.Empty;
            _searchBox.Text = string.Empty;

            _filterDateFrom = null;
            _dateFromEdit.EditValue = null;

            _filterDateTo = null;
            _dateToEdit.EditValue = null;

            _filterStatus = string.Empty;
            _statusFilter.SelectedIndex = 0;

            _ = LoadAsync();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _searchDebounceTimer?.Stop();
                _searchDebounceTimer?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
