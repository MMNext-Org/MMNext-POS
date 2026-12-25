using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Reports;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// List page for Outstanding entries (both Customer and Supplier).
    /// </summary>
    public partial class OutstandingListPage : AsyncFormBase
    {
        private readonly IOutstandingService _outstandingService;
        private readonly IServiceProvider _serviceProvider;
        private readonly ISupplierService _supplierService;
        private readonly ICustomerService _customerService;

        private DataGridView _grid = null!;
        private NativeComboBoxEdit _typeFilter = null!;
        private NativeButton _refreshButton = null!;
        private NativeButton _newSupplierButton = null!;
        private NativeButton _newCustomerButton = null!;
        private NativeButton _editButton = null!;
        private NativeButton _deleteButton = null!;
        private NativeButton _ageingButton = null!;
        private NativeLabel _statusLabel = null!;

        public OutstandingListPage(
            IOutstandingService outstandingService,
            IServiceProvider serviceProvider,
            ISupplierService supplierService,
            ICustomerService customerService)
        {
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));

            InitializeComponent();
        }

        private void InitializeComponent()
        {
            this.Text = "Outstanding Management";
            this.Size = new Size(1000, 700);
            this.MinimumSize = new Size(800, 500);
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = BrandTheme.Cream;
            this.ForeColor = BrandTheme.Text;

            // Toolbar controls
            _typeFilter = new NativeComboBoxEdit
            {
                Location = new Point(70, 12),
                Width = 180,
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            _typeFilter.Properties.Items.AddRange(new[] { "All", "Supplier Outstanding", "Customer Outstanding" });
            _typeFilter.SelectedIndex = 0;
            _typeFilter.EditValueChanged += async (s, e) => await LoadAsync();

            _refreshButton = new NativeButton
            {
                Text = "Refresh",
                Width = 100,
                Height = 48,
                Margin = new Padding(4, 2, 4, 2)
            };
            BrandTheme.StyleSecondaryButton(_refreshButton);
            _refreshButton.Click += async (s, e) => await LoadAsync();

            _newSupplierButton = new NativeButton
            {
                Text = "New Supplier Outstanding",
                Width = 180,
                Height = 48,
                Margin = new Padding(4, 2, 4, 2)
            };
            BrandTheme.StylePrimaryButton(_newSupplierButton);
            _newSupplierButton.Click += async (s, e) => await OpenNewSupplierOutstandingAsync();

            _newCustomerButton = new NativeButton
            {
                Text = "New Customer Outstanding",
                Width = 180,
                Height = 48,
                Margin = new Padding(4, 2, 4, 2)
            };
            BrandTheme.StylePrimaryButton(_newCustomerButton);
            _newCustomerButton.Click += async (s, e) => await OpenNewCustomerOutstandingAsync();

            _editButton = new NativeButton
            {
                Text = "Edit",
                Width = 100,
                Height = 48,
                Enabled = false
            };
            BrandTheme.StyleSecondaryButton(_editButton);
            _editButton.Click += async (s, e) => await OnEditAsync();

            _deleteButton = new NativeButton
            {
                Text = "Delete",
                Width = 100,
                Height = 48,
                Enabled = false
            };
            BrandTheme.StyleDangerOutlineButton(_deleteButton);
            _deleteButton.Click += async (s, e) => await OnDeleteAsync();

            _ageingButton = new NativeButton
            {
                Text = "AR Ageing",
                Width = 100,
                Height = 48,
                Margin = new Padding(4, 2, 4, 2)
            };
            BrandTheme.StyleSecondaryButton(_ageingButton);
            _ageingButton.Click += async (s, e) => await OpenAgeingReportAsync();

            // Toolbar: wrapping flow inside a card so actions never clip.
            var toolbar = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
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
            BrandTheme.StyleInput(_typeFilter);
            _typeFilter.Margin = new Padding(4, 2, 12, 2);
            toolbarFlow.Controls.Add(new NativeLabel
            {
                Text = "Type:",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(52, 30),
                Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                TextAlign = ContentAlignment.MiddleLeft
            });
            toolbarFlow.Controls.Add(_typeFilter);
            toolbarFlow.Controls.Add(_refreshButton);
            toolbarFlow.Controls.Add(_newSupplierButton);
            toolbarFlow.Controls.Add(_newCustomerButton);
            toolbarFlow.Controls.Add(_editButton);
            toolbarFlow.Controls.Add(_deleteButton);
            toolbarFlow.Controls.Add(_ageingButton);
            toolbar.Controls.Add(toolbarFlow);

            // Grid
            _grid = NativeGridHelper.CreateListGrid();
            _grid.SelectionChanged += OnSelectionChanged;
            _grid.DoubleClick += async (s, e) => await OnEditAsync();

            ConfigureColumns();

            // Status bar
            _statusLabel = new NativeLabel
            {
                Text = "Ready",
                Dock = DockStyle.Bottom,
                Height = 30,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.MutedText,
                Padding = new Padding(6, 0, 0, 0)
            };

            // Layout
            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(4)
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

            var gridCard = new CardPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(10, 10, 10, 10)
            };
            gridCard.Controls.Add(_grid);

            mainLayout.Controls.Add(toolbar, 0, 0);
            mainLayout.Controls.Add(gridCard, 0, 1);
            mainLayout.Controls.Add(_statusLabel, 0, 2);
            Controls.Add(mainLayout);
        }

        private void ConfigureColumns()
        {
            _grid.Columns.Clear();
            _grid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("Id", "ID", 60),
                NativeGridHelper.TextColumn("Type", "Type", 120),
                NativeGridHelper.TextColumn("PartyName", "Supplier/Customer", 200),
                NativeGridHelper.TextColumn("TransactionDate", "Date", 120, "g"),
                NativeGridHelper.TextColumn("DebitAmount", "Debit", 100, "c2"),
                NativeGridHelper.TextColumn("CreditAmount", "Credit", 100, "c2"),
                NativeGridHelper.TextColumn("Balance", "Balance", 100, "c2"),
                NativeGridHelper.TextColumn("Status", "Status", 80),
                NativeGridHelper.TextColumn("Description", "Description", 200)
            });
            NativeGridHelper.FinalizeColumns<OutstandingDisplayItem>(_grid);
        }

        private OutstandingDisplayItem? SelectedItem =>
            _grid.CurrentRow?.DataBoundItem as OutstandingDisplayItem;

        private async Task LoadAsync()
        {
            try
            {
                SetWaitCursor(true);
                var items = await GetItemsAsync();
                _grid.DataSource = new SortableBindingList<OutstandingDisplayItem>(items);
                NativeGridHelper.BestFitColumns(_grid);
                UpdateStatusBar(items.Count);
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load outstanding: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task<List<OutstandingDisplayItem>> GetItemsAsync()
        {
            var result = new List<OutstandingDisplayItem>();
            var filter = _typeFilter.Text;

            if (filter != "Customer Outstanding")
            {
                var supplierOutstanding = await _outstandingService.GetAllSupplierOutstandingAsync(CancellationToken);
                var suppliers = await _supplierService.GetAllAsync(CancellationToken);
                var supplierDict = suppliers.ToDictionary(s => s.Id, s => s.Name);

                foreach (var o in supplierOutstanding)
                {
                    result.Add(new OutstandingDisplayItem
                    {
                        Id = o.Id,
                        Type = "Supplier",
                        PartyId = o.SupplierId,
                        PartyName = supplierDict.TryGetValue(o.SupplierId, out var name) ? name : $"Supplier {o.SupplierId}",
                        TransactionDate = o.TransactionDate,
                        DebitAmount = o.DebitAmount,
                        CreditAmount = o.CreditAmount,
                        Balance = o.Balance,
                        Status = o.Status,
                        Description = o.Description
                    });
                }
            }

            if (filter != "Supplier Outstanding")
            {
                var customerOutstanding = await _outstandingService.GetAllCustomerOutstandingAsync(CancellationToken);
                var customers = await _customerService.GetAllAsync(CancellationToken);
                var customerDict = customers.ToDictionary(c => c.Id, c => c.Name);

                foreach (var o in customerOutstanding)
                {
                    result.Add(new OutstandingDisplayItem
                    {
                        Id = o.Id,
                        Type = "Customer",
                        PartyId = o.CustomerId,
                        PartyName = customerDict.TryGetValue(o.CustomerId, out var name) ? name : $"Customer {o.CustomerId}",
                        TransactionDate = o.TransactionDate,
                        DebitAmount = o.DebitAmount,
                        CreditAmount = o.CreditAmount,
                        Balance = o.Balance,
                        Status = o.Status,
                        Description = o.Description
                    });
                }
            }

            // Sort by date descending
            result.Sort((a, b) => b.TransactionDate.CompareTo(a.TransactionDate));

            return result;
        }

        private void UpdateStatusBar(int count)
        {
            _statusLabel.Text = $"{count} outstanding entries";
        }

        private void OnSelectionChanged(object? sender, EventArgs e)
        {
            bool hasRow = SelectedItem != null;
            _editButton.Enabled = hasRow;
            _deleteButton.Enabled = hasRow;
        }

        private async Task OnEditAsync()
        {
            {
                var item = SelectedItem;
                if (item != null)
                {
                    if (item.Type == "Supplier")
                    {
                        var list = await _outstandingService.GetSupplierOutstandingAsync(item.PartyId, CancellationToken);
                        var outstanding = list.FirstOrDefault(o => o.Id == item.Id);
                        if (outstanding != null)
                        {
                            using var dialog = new OutstandingForm(_outstandingService, _supplierService, _customerService);
                            dialog.ConfigureEditSupplier(outstanding);
                            if (dialog.ShowDialog(this) == DialogResult.OK)
                            {
                                await LoadAsync();
                            }
                        }
                    }
                    else
                    {
                        var list = await _outstandingService.GetCustomerOutstandingAsync(item.PartyId, CancellationToken);
                        var outstanding = list.FirstOrDefault(o => o.Id == item.Id);
                        if (outstanding != null)
                        {
                            using var dialog = new OutstandingForm(_outstandingService, _supplierService, _customerService);
                            dialog.ConfigureEditCustomer(outstanding);
                            if (dialog.ShowDialog(this) == DialogResult.OK)
                            {
                                await LoadAsync();
                            }
                        }
                    }
                }
            }
        }

        private async Task OnDeleteAsync()
        {
            {
                var item = SelectedItem;
                if (item != null && ShowConfirm($"Delete outstanding entry {item.Id}?"))
                {
                    await RunAsync(async ct =>
                    {
                        if (item.Type == "Supplier")
                        {
                            await _outstandingService.DeleteSupplierOutstandingAsync(item.Id, ct);
                        }
                        else
                        {
                            await _outstandingService.DeleteCustomerOutstandingAsync(item.Id, ct);
                        }
                        await LoadAsync();
                    });
                }
            }
        }

        private async Task OpenNewSupplierOutstandingAsync()
        {
            using var dialog = new OutstandingForm(_outstandingService, _supplierService, _customerService);
            dialog.ConfigureNewSupplier();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                await LoadAsync();
            }
        }

        private async Task OpenNewCustomerOutstandingAsync()
        {
            using var dialog = new OutstandingForm(_outstandingService, _supplierService, _customerService);
            dialog.ConfigureNewCustomer();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                await LoadAsync();
            }
        }

        private bool _loadInFlight;

        private async Task LoadGuardedAsync()
        {
            if (_loadInFlight) return;
            _loadInFlight = true;
            try { await LoadAsync(); }
            finally { _loadInFlight = false; }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _ = LoadGuardedAsync();
        }

        // Embedded pages (TopLevel = false) never fire OnShown, so the list
        // stayed empty until Refresh was pressed. Load whenever navigation
        // makes the page visible.
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) _ = LoadGuardedAsync();
        }

        private async Task OpenAgeingReportAsync()
        {
            await RunAsync(async ct =>
            {
                // Ageing report runs on the template engine; preview is
                // the native print-preview dialog (REPORTS-MIGRATION.md).
                var report = new CustomerAgeingReport(_outstandingService, _customerService);
                await report.PopulateAsync(DateTime.Now, ct);
                report.ShowPreview(this);
            });
        }
    }

    /// <summary>
    /// Display item for outstanding entries in the grid.
    /// </summary>
    public class OutstandingDisplayItem
    {
        public int Id { get; set; }
        public string Type { get; set; } = ""; // "Supplier" or "Customer"
        public int PartyId { get; set; }
        public string PartyName { get; set; } = "";
        public DateTime TransactionDate { get; set; }
        public decimal DebitAmount { get; set; }
        public decimal CreditAmount { get; set; }
        public decimal Balance { get; set; }
        public string Status { get; set; } = "";
        public string? Description { get; set; }
    }
}
