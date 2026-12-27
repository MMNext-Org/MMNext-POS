using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Reports;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Commercial POS outstanding (receivables / payables) page: KPI
    /// header (total receivable, total payable, overdue over 30 days,
    /// 90+ days), type / ageing / status filters and search, ageing
    /// bucket + due-date columns with overdue rows in red, and a
    /// Record Payment action. Customer payments go through
    /// <see cref="IOutstandingService.ApplyCustomerPaymentAsync"/>
    /// (oldest-first); supplier payments reduce the selected payable.
    /// Due date is derived from standard 30-day credit terms because
    /// outstanding rows carry no due-date field.
    /// </summary>
    public partial class OutstandingListPage : AsyncFormBase
    {
        private const int CreditTermsDays = 30;

        private readonly IOutstandingService _outstandingService;
        private readonly IServiceProvider _serviceProvider;
        private readonly ISupplierService _supplierService;
        private readonly ICustomerService _customerService;

        private DataGridView _grid = null!;
        private NativeTextEdit _searchBox = null!;
        private NativeComboBoxEdit _typeFilter = null!;
        private NativeComboBoxEdit _ageingFilter = null!;
        private NativeComboBoxEdit _statusFilter = null!;
        private NativeButton _refreshButton = null!;
        private NativeButton _paymentButton = null!;
        private NativeButton _newSupplierButton = null!;
        private NativeButton _newCustomerButton = null!;
        private NativeButton _editButton = null!;
        private NativeButton _deleteButton = null!;
        private NativeButton _ageingButton = null!;
        private NativeLabel _statusLabel = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private List<OutstandingDisplayItem> _allItems = new();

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
            Text = "Outstanding";
            Size = new Size(1200, 800);
            MinimumSize = new Size(1000, 600);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = BrandTheme.Cream;
            ForeColor = BrandTheme.Text;

            _searchBox = new NativeTextEdit
            {
                Width = 340,
                Height = 48,
                Margin = new Padding(4, 2, 12, 2),
                Font = new Font(BrandTheme.FontFamily, 12F),
                Properties = { NullValuePrompt = "🔍 Customer / Supplier / Description..." }
            };
            BrandTheme.StyleInput(_searchBox);
            _searchBox.EditValueChanged += (s, e) => ApplyFilters();

            _refreshButton = ToolbarButton("↻ Refresh", 130, BrandTheme.StyleSecondaryButton,
                async (s, e) => await LoadAsync());
            _paymentButton = ToolbarButton("💰 Record Payment", 210, BrandTheme.StylePayButton,
                async (s, e) => await OnRecordPaymentAsync());
            _paymentButton.Font = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold);
            _paymentButton.Enabled = false;
            _newCustomerButton = ToolbarButton("＋ Customer Debt", 190, BrandTheme.StylePrimaryButton,
                async (s, e) => await OpenNewCustomerOutstandingAsync());
            _newSupplierButton = ToolbarButton("＋ Supplier Debt", 190, BrandTheme.StylePrimaryButton,
                async (s, e) => await OpenNewSupplierOutstandingAsync());
            _editButton = ToolbarButton("✎ Edit", 110, BrandTheme.StyleSecondaryButton,
                async (s, e) => await OnEditAsync());
            _editButton.Enabled = false;
            _deleteButton = ToolbarButton("🗑 Delete", 120, BrandTheme.StyleDangerOutlineButton,
                async (s, e) => await OnDeleteAsync());
            _deleteButton.Enabled = false;
            _ageingButton = ToolbarButton("AR Ageing", 140, BrandTheme.StyleSecondaryButton,
                async (s, e) => await OpenAgeingReportAsync());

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
            toolbarFlow.Controls.Add(_searchBox);
            toolbarFlow.Controls.Add(_refreshButton);
            toolbarFlow.Controls.Add(_paymentButton);
            toolbarFlow.Controls.Add(_newCustomerButton);
            toolbarFlow.Controls.Add(_newSupplierButton);
            toolbarFlow.Controls.Add(_editButton);
            toolbarFlow.Controls.Add(_deleteButton);
            toolbarFlow.Controls.Add(_ageingButton);
            toolbar.Controls.Add(toolbarFlow);

            var bar = CommercialListUi.AttachFilterBar(toolbar);
            _typeFilter = CommercialListUi.AddFilterCombo(bar, "Type", 230,
                "All", "Customer Outstanding", "Supplier Outstanding");
            _ageingFilter = CommercialListUi.AddFilterCombo(bar, "Ageing", 190,
                "All", "0-30 days", "31-60 days", "61-90 days", "90+ days");
            _statusFilter = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Open", "Cleared", "Closed", "Credit");
            foreach (var combo in new[] { _typeFilter, _ageingFilter, _statusFilter })
                combo.EditValueChanged += (s, e) => ApplyFilters();

            _kpiValues = CommercialListUi.AttachKpiStrip(toolbar,
                ("Total Receivable", BrandTheme.Primary),
                ("Total Payable", BrandTheme.Warning),
                ("Overdue (30+ days)", BrandTheme.Danger),
                ("90+ Days", BrandTheme.Danger));

            _grid = NativeGridHelper.CreateListGrid();
            _grid.SelectionChanged += OnSelectionChanged;
            _grid.DoubleClick += async (s, e) => await OnEditAsync();
            _grid.CellFormatting += Grid_CellFormatting;
            ConfigureColumns();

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

        private static NativeButton ToolbarButton(
            string text, int width, Action<Button> style, EventHandler onClick)
        {
            var button = new NativeButton
            {
                Text = text,
                Width = width,
                Height = 48,
                Margin = new Padding(4, 2, 4, 2)
            };
            style(button);
            button.Click += onClick;
            return button;
        }

        private void ConfigureColumns()
        {
            _grid.Columns.Clear();
            _grid.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("Type", "Type", 120),
                CommercialListUi.TextColumn("PartyName", "Customer / Supplier", 230),
                CommercialListUi.TextColumn("TransactionDate", "Date", 140),
                CommercialListUi.TextColumn("DueDate", "Due Date", 140),
                CommercialListUi.TextColumn("Ageing", "Ageing", 130),
                CommercialListUi.MoneyColumn("DebitAmount", "Debit", 130),
                CommercialListUi.MoneyColumn("CreditAmount", "Credit", 130),
                CommercialListUi.MoneyColumn("Balance", "Balance", 150),
                CommercialListUi.TextColumn("Status", "Status", 120),
                CommercialListUi.TextColumn("Description", "Description", 260)
            });
            NativeGridHelper.FinalizeColumns<OutstandingDisplayItem>(_grid);
        }

        private OutstandingDisplayItem? SelectedItem =>
            _grid.CurrentRow?.DataBoundItem as OutstandingDisplayItem;

        private static int AgeDays(OutstandingDisplayItem item) =>
            Math.Max(0, (DateTime.Today - item.TransactionDate.ToLocalTime().Date).Days);

        private static string AgeingBucket(int days) => days switch
        {
            <= 30 => "0-30 days",
            <= 60 => "31-60 days",
            <= 90 => "61-90 days",
            _ => "90+ days"
        };

        private static bool IsOverdue(OutstandingDisplayItem item) =>
            item.Status == "Open" && item.Balance > 0 && AgeDays(item) > CreditTermsDays;

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not OutstandingDisplayItem item) return;
            var column = _grid.Columns[e.ColumnIndex].DataPropertyName;
            var overdue = IsOverdue(item);

            switch (column)
            {
                case "Type":
                    e.Value = FormLocalizer.Translate(item.Type);
                    e.FormattingApplied = true;
                    CommercialListUi.Badge(e.CellStyle,
                        item.Type == "Customer" ? BrandTheme.Primary : BrandTheme.Warning);
                    break;
                case "TransactionDate":
                    e.Value = item.TransactionDate.ToLocalTime().ToString("yyyy-MM-dd");
                    e.FormattingApplied = true;
                    break;
                case "DueDate":
                    e.Value = item.TransactionDate.ToLocalTime().AddDays(CreditTermsDays)
                        .ToString("yyyy-MM-dd");
                    e.FormattingApplied = true;
                    if (overdue && e.CellStyle != null)
                    {
                        e.CellStyle.ForeColor = BrandTheme.DangerText;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "Ageing":
                    e.Value = $"{AgeDays(item)} d • {AgeingBucket(AgeDays(item))}";
                    e.FormattingApplied = true;
                    if (overdue)
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                    else if (item.Status == "Open")
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                    else if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "Balance":
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                        if (overdue) e.CellStyle.ForeColor = BrandTheme.DangerText;
                    }
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(
                        overdue ? "Overdue" : item.Status ?? string.Empty);
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, overdue ? "Overdue" : item.Status);
                    break;
            }
        }

        private async Task LoadAsync()
        {
            try
            {
                SetWaitCursor(true);
                _allItems = await GetItemsAsync();
                UpdateKpis();
                ApplyFilters();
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

        private void ApplyFilters()
        {
            IEnumerable<OutstandingDisplayItem> filtered = _allItems;

            if (_typeFilter.Text == "Customer Outstanding")
                filtered = filtered.Where(i => i.Type == "Customer");
            else if (_typeFilter.Text == "Supplier Outstanding")
                filtered = filtered.Where(i => i.Type == "Supplier");

            if (_ageingFilter.Text != "All")
                filtered = filtered.Where(i => AgeingBucket(AgeDays(i)) == _ageingFilter.Text);

            if (_statusFilter.Text != "All")
                filtered = filtered.Where(i => i.Status == _statusFilter.Text);

            var keyword = _searchBox.Text?.Trim();
            if (!string.IsNullOrEmpty(keyword))
            {
                filtered = filtered.Where(i =>
                    i.PartyName.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                    || (i.Description?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            var items = filtered.ToList();
            _grid.DataSource = new SortableBindingList<OutstandingDisplayItem>(items);
            ConfigureColumns();
            NativeGridHelper.BestFitColumns(_grid);
            _statusLabel.Text = FormLocalizer.TranslateMessage($"{items.Count} outstanding entries");
            OnSelectionChanged(null, EventArgs.Empty);
        }

        private void UpdateKpis()
        {
            if (_kpiValues.Length < 4) return;
            var open = _allItems.Where(i => i.Status == "Open" && i.Balance > 0).ToList();
            _kpiValues[0].Text = CommercialListUi.Money(
                open.Where(i => i.Type == "Customer").Sum(i => i.Balance));
            _kpiValues[1].Text = CommercialListUi.Money(
                open.Where(i => i.Type == "Supplier").Sum(i => i.Balance));
            _kpiValues[2].Text = CommercialListUi.Money(
                open.Where(IsOverdue).Sum(i => i.Balance));
            _kpiValues[3].Text = CommercialListUi.Money(
                open.Where(i => AgeDays(i) > 90).Sum(i => i.Balance));
        }

        private async Task<List<OutstandingDisplayItem>> GetItemsAsync()
        {
            var result = new List<OutstandingDisplayItem>();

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

            result.Sort((a, b) => b.TransactionDate.CompareTo(a.TransactionDate));
            return result;
        }

        private void OnSelectionChanged(object? sender, EventArgs e)
        {
            var item = SelectedItem;
            _editButton.Enabled = item != null;
            _deleteButton.Enabled = item != null;
            _paymentButton.Enabled = item != null && item.Status == "Open" && item.Balance > 0;
        }

        private async Task OnRecordPaymentAsync()
        {
            var item = SelectedItem;
            if (item == null || item.Status != "Open" || item.Balance <= 0)
            {
                ShowInfo("Please select an open outstanding entry.");
                return;
            }

            using var dialog = new RecordPaymentDialog(item);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            await RunAsync(async ct =>
            {
                if (item.Type == "Customer")
                {
                    await _outstandingService.ApplyCustomerPaymentAsync(
                        item.PartyId, dialog.Amount, null, null,
                        $"Payment ({dialog.Method}) recorded from Outstanding page", ct);
                }
                else
                {
                    var rows = await _outstandingService.GetSupplierOutstandingAsync(item.PartyId, ct);
                    var row = rows.FirstOrDefault(o => o.Id == item.Id)
                        ?? throw new InvalidOperationException("Supplier outstanding entry no longer exists.");
                    var applied = Math.Min(dialog.Amount, row.Balance);
                    row.DebitAmount += applied;
                    row.Balance -= applied;
                    row.Description = (row.Description ?? string.Empty)
                        + $" | Payment ({dialog.Method}): {applied:#,##0} Ks";
                    if (row.Balance <= 0)
                    {
                        row.Balance = 0;
                        row.Status = "Cleared";
                    }
                    await _outstandingService.UpdateSupplierOutstandingAsync(row, ct);
                }
                await LoadAsync();
            });
        }

        private async Task OnEditAsync()
        {
            var item = SelectedItem;
            if (item == null) return;

            if (item.Type == "Supplier")
            {
                var list = await _outstandingService.GetSupplierOutstandingAsync(item.PartyId, CancellationToken);
                var outstanding = list.FirstOrDefault(o => o.Id == item.Id);
                if (outstanding != null)
                {
                    using var dialog = new OutstandingForm(_outstandingService, _supplierService, _customerService);
                    dialog.ConfigureEditSupplier(outstanding);
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        await LoadAsync();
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
                        await LoadAsync();
                }
            }
        }

        private async Task OnDeleteAsync()
        {
            var item = SelectedItem;
            if (item != null && ShowConfirm($"Delete outstanding entry {item.Id}?"))
            {
                await RunAsync(async ct =>
                {
                    if (item.Type == "Supplier")
                        await _outstandingService.DeleteSupplierOutstandingAsync(item.Id, ct);
                    else
                        await _outstandingService.DeleteCustomerOutstandingAsync(item.Id, ct);
                    await LoadAsync();
                });
            }
        }

        private async Task OpenNewSupplierOutstandingAsync()
        {
            using var dialog = new OutstandingForm(_outstandingService, _supplierService, _customerService);
            dialog.ConfigureNewSupplier();
            if (dialog.ShowDialog(this) == DialogResult.OK)
                await LoadAsync();
        }

        private async Task OpenNewCustomerOutstandingAsync()
        {
            using var dialog = new OutstandingForm(_outstandingService, _supplierService, _customerService);
            dialog.ConfigureNewCustomer();
            if (dialog.ShowDialog(this) == DialogResult.OK)
                await LoadAsync();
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

        // Embedded pages (TopLevel = false) never fire OnShown, so load
        // whenever navigation makes the page visible.
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) _ = LoadGuardedAsync();
        }

        private async Task OpenAgeingReportAsync()
        {
            await RunAsync(async ct =>
            {
                var report = new CustomerAgeingReport(_outstandingService, _customerService);
                await report.PopulateAsync(DateTime.Now, ct);
                report.ShowPreview(this);
            });
        }

        /// <summary>Amount + method prompt for recording a payment.</summary>
        private sealed class RecordPaymentDialog : AsyncFormBase
        {
            private readonly NativeSpinEdit _amountEdit;
            private readonly NativeComboBoxEdit _methodCombo;

            public decimal Amount => _amountEdit.Value;
            public string Method => _methodCombo.Text;

            public RecordPaymentDialog(OutstandingDisplayItem item)
            {
                Text = "Record Payment";
                Size = new Size(520, 420);
                MinimumSize = new Size(460, 380);
                StartPosition = FormStartPosition.CenterParent;
                BackColor = BrandTheme.Cream;
                ForeColor = BrandTheme.Text;

                var header = new NativeLabel
                {
                    Text = item.PartyName,
                    Dock = DockStyle.Top,
                    Height = 48,
                    AutoSizeMode = NativeLabelAutoSizeMode.None,
                    Font = new Font(BrandTheme.FontFamily, 15F, FontStyle.Bold),
                    ForeColor = BrandTheme.PrimaryText,
                    Padding = new Padding(16, 10, 16, 4)
                };
                var balanceLabel = new NativeLabel
                {
                    Text = $"Balance: {CommercialListUi.Money(item.Balance)}",
                    Dock = DockStyle.Top,
                    Height = 34,
                    AutoSizeMode = NativeLabelAutoSizeMode.None,
                    Font = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold),
                    ForeColor = BrandTheme.DangerText,
                    Padding = new Padding(16, 2, 16, 8)
                };

                var layout = new TableLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    ColumnCount = 2,
                    RowCount = 2,
                    Padding = new Padding(16, 8, 16, 8)
                };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));

                _amountEdit = new NativeSpinEdit
                {
                    Dock = DockStyle.Fill,
                    Height = 52,
                    Value = item.Balance,
                    Properties = { MinValue = 1, MaxValue = 999999999, Increment = 1000, IsFloatValue = true }
                };
                BrandTheme.StyleInput(_amountEdit);
                _methodCombo = new NativeComboBoxEdit
                {
                    Dock = DockStyle.Fill,
                    Height = 52,
                    Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
                };
                BrandTheme.StyleInput(_methodCombo);
                _methodCombo.Properties.Items.AddRange(new[]
                    { "Cash", "Card", "Bank Transfer", "QR", "KBZPay", "WavePay" });
                _methodCombo.SelectedIndex = 0;

                layout.Controls.Add(FieldLabel("Amount (Ks)"), 0, 0);
                layout.Controls.Add(_amountEdit, 1, 0);
                layout.Controls.Add(FieldLabel("Payment Method"), 0, 1);
                layout.Controls.Add(_methodCombo, 1, 1);

                var buttons = new FlowLayoutPanel
                {
                    Dock = DockStyle.Bottom,
                    Height = 76,
                    FlowDirection = FlowDirection.RightToLeft,
                    Padding = new Padding(12),
                    BackColor = BrandTheme.Cream
                };
                var saveButton = new NativeButton { Text = "✓ Record Payment", Width = 210, Height = 52 };
                BrandTheme.StylePayButton(saveButton);
                saveButton.Click += (s, e) =>
                {
                    if (_amountEdit.Value <= 0)
                    {
                        ShowInfo("Payment amount must be positive.");
                        return;
                    }
                    DialogResult = DialogResult.OK;
                    Close();
                };
                var cancelButton = new NativeButton { Text = "Cancel", Width = 150, Height = 52 };
                BrandTheme.StyleGhostButton(cancelButton);
                cancelButton.Click += (s, e) =>
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                };
                buttons.Controls.Add(saveButton);
                buttons.Controls.Add(cancelButton);

                Controls.Add(layout);
                Controls.Add(buttons);
                Controls.Add(balanceLabel);
                Controls.Add(header);
            }

            private static NativeLabel FieldLabel(string text) => new()
            {
                Text = text,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                TextAlign = ContentAlignment.MiddleLeft
            };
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
