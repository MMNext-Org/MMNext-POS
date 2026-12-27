using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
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
    /// Commercial POS sales list: date-preset + customer/cashier/payment/
    /// status filters, KPI summary header (total sales, invoice count,
    /// average bill, total discount), status badges, invoice detail on
    /// double-click, and New Sale / Hold / Resume / Return / Void / Print
    /// toolbar actions. Cashiers see only their own sales; void and return
    /// require manager approval unless the role holds the permission.
    /// Sale dates are stored in UTC and displayed/filtered in local time.
    /// </summary>
    public partial class SalesListPage : ListPage<Sale, ISalesService>
    {
        private enum DatePreset { All, Today, ThisWeek, ThisMonth, Custom }

        private sealed class FilterOption
        {
            public int? Id { get; init; }
            public string Label { get; init; } = string.Empty;
            public override string ToString() => Label;
        }

        private const int MaxRows = 500;

        private readonly ISaleTempService _saleTempService;

        private NativeButton _newSaleButton = null!;
        private NativeButton _holdSaleButton = null!;
        private NativeButton _resumeDraftButton = null!;
        private NativeButton _returnButton = null!;
        private NativeButton _voidSaleButton = null!;
        private NativeButton _printReceiptButton = null!;
        private NativeButton _viewDetailsButton = null!;

        private readonly Dictionary<DatePreset, NativeButton> _presetButtons = new();
        private NativeComboBoxEdit _customerFilter = null!;
        private NativeComboBoxEdit _cashierFilter = null!;
        private NativeComboBoxEdit _paymentFilter = null!;
        private NativeComboBoxEdit _salesStatusFilter = null!;
        private bool _suppressFilterEvents;

        private NativeLabel _summaryTotalValue = null!;
        private NativeLabel _summaryCountValue = null!;
        private NativeLabel _summaryAverageValue = null!;
        private NativeLabel _summaryDiscountValue = null!;
        private (decimal Total, int Count, decimal Average, decimal Discount) _summary;
        private Font? _totalCellFont;
        private Font? _statusCellFont;

        private DatePreset _preset = DatePreset.All;
        private IReadOnlyDictionary<int, Customer> _customersById = new Dictionary<int, Customer>();
        private IReadOnlyDictionary<int, User> _usersById = new Dictionary<int, User>();

        public SalesListPage(
            ISalesService service,
            ISaleTempService saleTempService,
            IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            _saleTempService = saleTempService ?? throw new ArgumentNullException(nameof(saleTempService));
        }

        protected override string GetPageTitle() => "Sales";

        // Base New/Edit/Delete were no-ops here; the real actions are the
        // New Sale / Hold / Resume / Return / Void / Print toolbar buttons.
        protected override bool ShowNewButton => false;
        protected override bool ShowEditButton => false;
        protected override bool ShowDeleteButton => false;

        private IUserSession? Session => _serviceProvider.GetService<IUserSession>();

        private bool HasRole(string code) =>
            Session?.Roles?.Any(r => string.Equals(r.Code, code, StringComparison.OrdinalIgnoreCase)) == true;

        /// <summary>Cashier without Admin/Manager sees only their own sales.</summary>
        private bool CashierOnly => HasRole("Cashier") && !HasRole("Admin") && !HasRole("Manager");

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            // Sale statuses in the advanced-filter panel (custom dates live there).
            _statusFilter.Properties.Items.Clear();
            _statusFilter.Properties.Items.AddRange(new[]
            {
                "All", "Completed", "Voided", "Returned", "PartiallyReturned", "Draft", "Hold"
            });
            _statusFilter.SelectedIndex = 0;
            _statusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };
            _dateFromEdit.EditValueChanged += (s, e) => OnCustomDateChanged();
            _dateToEdit.EditValueChanged += (s, e) => OnCustomDateChanged();

            var canSell = Session?.Roles == null || Session.Roles.Count == 0
                || HasRole("Admin") || HasRole("Manager") || HasRole("Cashier");

            _newSaleButton = AppendToolbarButton("＋ New Sale", async (s, e) => await OpenSaleDialogAsync<NewSaleForm>(), 170);
            BrandTheme.StylePayButton(_newSaleButton);
            _newSaleButton.Font = new Font(BrandTheme.FontFamily, 13F, FontStyle.Bold);
            _newSaleButton.ToolTip = "Start a new sale";
            _newSaleButton.Visible = canSell;

            _holdSaleButton = AppendToolbarButton("⏸ Hold Sale", async (s, e) => await OpenSaleDialogAsync<SalesHoldForm>(), 150);
            BrandTheme.StyleWarningButton(_holdSaleButton);
            _holdSaleButton.ToolTip = "Hold a sale for later";
            _holdSaleButton.Visible = canSell;

            _resumeDraftButton = AppendToolbarButton("Resume Draft", async (s, e) => await OnResumeDraftAsync(), 150);
            _resumeDraftButton.ToolTip = "Resume a saved draft";

            _viewDetailsButton = AppendToolbarButton("View Details", async (s, e) => await OnViewDetailsAsync(), 150);
            _viewDetailsButton.Enabled = false;

            _returnButton = AppendToolbarButton("↩ Return", async (s, e) => await OnReturnAsync(), 130);
            _returnButton.ToolTip = "Return items from the selected sale";
            _returnButton.Enabled = false;

            _voidSaleButton = AppendToolbarButton("✕ Void Sale", async (s, e) => await OnVoidSaleAsync(), 150);
            BrandTheme.StyleDangerOutlineButton(_voidSaleButton);
            _voidSaleButton.ToolTip = "Void a completed sale";
            _voidSaleButton.Enabled = false;

            _printReceiptButton = AppendToolbarButton("Print Receipt", async (s, e) => await OnPrintReceiptAsync(), 160);
            _printReceiptButton.ToolTip = "Print receipt for the selected sale";
            _printReceiptButton.Enabled = false;

            var flow = _toolbar.Controls.OfType<FlowLayoutPanel>().First();
            flow.SetFlowBreak(_printReceiptButton, true);
            var filterBar = BuildFilterBar();
            flow.Controls.Add(filterBar);
            CommercialListUi.MakeResponsiveWidth(filterBar, flow);
            var summary = BuildSummaryStrip();
            flow.Controls.Add(summary);
            flow.SetFlowBreak(summary, true);
            CommercialListUi.MakeResponsiveWidth(summary, flow);

            _searchBox.Properties.NullValuePrompt = "🔍 Invoice No / Customer / Phone...";
            _grid.SelectionChanged += (s, e) => UpdateActionButtons();
            _grid.CellDoubleClick += async (s, e) =>
            {
                if (e.RowIndex >= 0) await OnViewDetailsAsync();
            };
            _grid.CellFormatting += Grid_CellFormatting;

            FormLocalizer.LanguageChanged += UpdateSummaryLabels;
            UpdatePresetButtons();
        }

        private Panel BuildFilterBar()
        {
            var bar = new FlowLayoutPanel
            {
                Width = 1120,
                Height = 116,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(4, 6, 4, 2),
                BackColor = BrandTheme.Surface,
                Margin = new Padding(4, 2, 4, 2)
            };

            foreach (var (preset, label) in new[]
            {
                (DatePreset.Today, "Today"),
                (DatePreset.ThisWeek, "This Week"),
                (DatePreset.ThisMonth, "This Month"),
                (DatePreset.All, "All"),
                (DatePreset.Custom, "Custom")
            })
            {
                var button = new NativeButton
                {
                    Text = label,
                    Width = 130,
                    Height = 48,
                    Margin = new Padding(4, 2, 4, 2)
                };
                var captured = preset;
                button.Click += (s, e) => SetPreset(captured);
                _presetButtons[preset] = button;
                bar.Controls.Add(button);
            }

            _customerFilter = AddFilterCombo(bar, "Customer", 220);
            _cashierFilter = AddFilterCombo(bar, "Cashier", 200);
            _paymentFilter = AddFilterCombo(bar, "Payment Method", 190);
            _paymentFilter.Properties.Items.AddRange(new[]
            {
                "All", "Cash", "Card", "Bank Transfer", "QR", "KBZPay", "WavePay", "Credit", "Split"
            });
            _paymentFilter.SelectedIndex = 0;

            _salesStatusFilter = AddFilterCombo(bar, "Status", 200);
            _salesStatusFilter.Properties.Items.AddRange(new[]
            {
                "All", "Completed", "Voided", "Returned", "PartiallyReturned", "Draft", "Hold"
            });
            _salesStatusFilter.SelectedIndex = 0;
            _salesStatusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                _filterStatus = _salesStatusFilter.Text == "All" ? string.Empty : _salesStatusFilter.Text;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            _customerFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _cashierFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _paymentFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            return bar;
        }

        private static NativeComboBoxEdit AddFilterCombo(FlowLayoutPanel bar, string label, int width)
        {
            bar.Controls.Add(new NativeLabel
            {
                Text = label + ":",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(110, 48),
                Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                TextAlign = ContentAlignment.MiddleRight,
                Margin = new Padding(8, 2, 2, 2)
            });
            var combo = new NativeComboBoxEdit
            {
                Width = width,
                Height = 48,
                Margin = new Padding(2, 2, 8, 2),
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            BrandTheme.StyleInput(combo);
            bar.Controls.Add(combo);
            return combo;
        }

        private Panel BuildSummaryStrip()
        {
            var strip = new TableLayoutPanel
            {
                Width = 1120,
                Height = 118,
                ColumnCount = 4,
                RowCount = 1,
                BackColor = BrandTheme.Surface,
                Margin = new Padding(4, 2, 4, 4),
                Padding = new Padding(2)
            };
            for (var i = 0; i < 4; i++)
                strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

            strip.Controls.Add(SummaryCard("Total Sales", BrandTheme.Primary, out _summaryTotalValue), 0, 0);
            strip.Controls.Add(SummaryCard("Invoices", BrandTheme.Accent, out _summaryCountValue), 1, 0);
            strip.Controls.Add(SummaryCard("Average Bill", BrandTheme.Primary, out _summaryAverageValue), 2, 0);
            strip.Controls.Add(SummaryCard("Total Discount", BrandTheme.Warning, out _summaryDiscountValue), 3, 0);
            return strip;
        }

        private static CardPanel SummaryCard(string title, Color accent, out NativeLabel valueLabel)
        {
            var card = BrandTheme.CreateKpiCard(title, accent, out valueLabel);
            valueLabel.Font = new Font(BrandTheme.FontFamily, 16F, FontStyle.Bold);
            return card;
        }

        private void SetPreset(DatePreset preset)
        {
            _preset = preset;
            UpdatePresetButtons();
            if (preset == DatePreset.Custom && !_isAdvancedFilterExpanded)
                ToggleAdvancedFilter();
            _ = LoadAsync();
        }

        private void OnCustomDateChanged()
        {
            if (_suppressFilterEvents) return;
            if (_preset != DatePreset.Custom)
            {
                _preset = DatePreset.Custom;
                UpdatePresetButtons();
            }
            _ = LoadAsync();
        }

        private void UpdatePresetButtons()
        {
            foreach (var (preset, button) in _presetButtons)
            {
                if (preset == _preset)
                    BrandTheme.StylePrimaryButton(button);
                else
                    BrandTheme.StyleGhostButton(button);
                button.Height = 48;
            }
        }

        private void SyncStatusCombo(string status)
        {
            _suppressFilterEvents = true;
            try
            {
                var text = string.IsNullOrEmpty(status) ? "All" : status;
                if (_salesStatusFilter.Text != text) _salesStatusFilter.Text = text;
                if (_statusFilter.Text != text) _statusFilter.Text = text;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
        }

        protected override void ClearFilters()
        {
            _preset = DatePreset.All;
            UpdatePresetButtons();
            _suppressFilterEvents = true;
            try
            {
                if (_customerFilter.Items.Count > 0) _customerFilter.SelectedIndex = 0;
                if (_cashierFilter.Items.Count > 0) _cashierFilter.SelectedIndex = 0;
                _paymentFilter.SelectedIndex = 0;
                _salesStatusFilter.SelectedIndex = 0;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
            base.ClearFilters();
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "InvoiceNo", HeaderText = "Invoice No", Width = 140 },
                new DataGridViewTextBoxColumn { DataPropertyName = "SaleDate", HeaderText = "Date", Width = 150 },
                new DataGridViewTextBoxColumn { DataPropertyName = "CustomerName", HeaderText = "Customer", Width = 190 },
                new DataGridViewTextBoxColumn { DataPropertyName = "CashierName", HeaderText = "Cashier", Width = 140 },
                new DataGridViewTextBoxColumn { DataPropertyName = "ItemCount", HeaderText = "Items", Width = 80 },
                new DataGridViewTextBoxColumn { DataPropertyName = "SubTotal", HeaderText = "Subtotal", Width = 120, DefaultCellStyle = { Format = "#,##0", Alignment = DataGridViewContentAlignment.MiddleRight } },
                new DataGridViewTextBoxColumn { DataPropertyName = "DiscountAmount", HeaderText = "Discount", Width = 110, DefaultCellStyle = { Format = "#,##0", Alignment = DataGridViewContentAlignment.MiddleRight } },
                new DataGridViewTextBoxColumn { DataPropertyName = "TaxAmount", HeaderText = "Tax", Width = 100, DefaultCellStyle = { Format = "#,##0", Alignment = DataGridViewContentAlignment.MiddleRight } },
                new DataGridViewTextBoxColumn { DataPropertyName = "TotalAmount", HeaderText = "Total", Width = 130, DefaultCellStyle = { Format = "#,##0", Alignment = DataGridViewContentAlignment.MiddleRight } },
                new DataGridViewTextBoxColumn { DataPropertyName = "PaymentMethod", HeaderText = "Payment Method", Width = 140 },
                new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Status", Width = 150 }
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Sale sale) return;
            var column = _grid.Columns[e.ColumnIndex].DataPropertyName;

            switch (column)
            {
                case "InvoiceNo":
                    e.Value = string.IsNullOrWhiteSpace(sale.InvoiceNo) ? $"#{sale.Id}" : sale.InvoiceNo;
                    e.FormattingApplied = true;
                    break;
                case "SaleDate":
                    e.Value = sale.SaleDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                    e.FormattingApplied = true;
                    break;
                case "CustomerName":
                    e.Value = string.IsNullOrWhiteSpace(sale.CustomerName)
                        ? FormLocalizer.Translate("Walk-in")
                        : sale.CustomerName;
                    e.FormattingApplied = true;
                    break;
                case "CashierName":
                    e.Value = string.IsNullOrWhiteSpace(sale.CashierName) ? "—" : sale.CashierName;
                    e.FormattingApplied = true;
                    break;
                case "TotalAmount":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = _totalCellFont ??= new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(sale.Status ?? string.Empty);
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Font = _statusCellFont ??= new Font(BrandTheme.FontFamily, 10.5F, FontStyle.Bold);
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        (e.CellStyle.BackColor, e.CellStyle.ForeColor) = sale.Status switch
                        {
                            "Completed" => (BrandTheme.Blend(BrandTheme.Primary, BrandTheme.Surface, 0.82), BrandTheme.PrimaryText),
                            "Voided" => (BrandTheme.Blend(BrandTheme.Danger, BrandTheme.Surface, 0.82), BrandTheme.Danger),
                            "Returned" or "PartiallyReturned" =>
                                (BrandTheme.Blend(BrandTheme.Warning, BrandTheme.Surface, 0.78), BrandTheme.Text),
                            _ => (BrandTheme.CreamAlt, BrandTheme.MutedText)
                        };
                    }
                    break;
            }
        }

        private void UpdateActionButtons()
        {
            var sale = SelectedEntity;
            _viewDetailsButton.Enabled = sale != null;
            _printReceiptButton.Enabled = sale != null;
            _voidSaleButton.Enabled = sale?.Status == "Completed";
            _returnButton.Enabled = sale?.Status is "Completed" or "PartiallyReturned";
        }

        public override async Task LoadAsync(CancellationToken cancellationToken = default)
        {
            await LoadLookupsAsync(cancellationToken);
            await base.LoadAsync(cancellationToken);
            UpdateActionButtons();
        }

        private async Task LoadLookupsAsync(CancellationToken cancellationToken)
        {
            try
            {
                var customerService = _serviceProvider.GetService<ICustomerService>();
                var customers = customerService == null
                    ? null
                    : await customerService.GetAllAsync(cancellationToken);
                _customersById = (customers ?? Enumerable.Empty<Customer>())
                    .GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First());

                var userService = _serviceProvider.GetService<IUserService>();
                var users = userService == null
                    ? null
                    : await userService.GetAllAsync(cancellationToken);
                _usersById = (users ?? Enumerable.Empty<User>())
                    .GroupBy(u => u.Id).ToDictionary(g => g.Key, g => g.First());

                PopulateFilterCombo(_customerFilter,
                    _customersById.Values.OrderBy(c => c.Name)
                        .Select(c => new FilterOption { Id = c.Id, Label = c.Name }));
                PopulateFilterCombo(_cashierFilter,
                    _usersById.Values.OrderBy(u => u.FullName ?? u.Username)
                        .Select(u => new FilterOption { Id = u.Id, Label = u.FullName ?? u.Username ?? $"#{u.Id}" }));
                _cashierFilter.Enabled = !CashierOnly;
            }
            catch
            {
                // Lookup failure must not block the sales list itself;
                // names fall back to Walk-in / — and filters stay "All".
            }
        }

        private void PopulateFilterCombo(NativeComboBoxEdit combo, IEnumerable<FilterOption> options)
        {
            var selectedId = (combo.SelectedItem as FilterOption)?.Id;
            _suppressFilterEvents = true;
            try
            {
                combo.Properties.Items.Clear();
                combo.Properties.Items.Add(new FilterOption { Id = null, Label = "All" });
                foreach (var option in options) combo.Properties.Items.Add(option);
                var index = 0;
                for (var i = 0; i < combo.Items.Count; i++)
                {
                    if ((combo.Items[i] as FilterOption)?.Id == selectedId) { index = i; break; }
                }
                combo.SelectedIndex = index;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
        }

        protected override async Task<IEnumerable<Sale>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var sales = (await _service.GetAllAsync()).AsEnumerable();

            if (CashierOnly)
            {
                var myId = Session?.CurrentUser?.Id;
                sales = sales.Where(s => s.CreatedBy.HasValue && s.CreatedBy == myId);
            }

            var (fromUtc, toUtcExclusive) = PresetRangeUtc();
            if (fromUtc.HasValue) sales = sales.Where(s => s.SaleDate >= fromUtc.Value);
            if (toUtcExclusive.HasValue) sales = sales.Where(s => s.SaleDate < toUtcExclusive.Value);

            var customerId = (_customerFilter?.SelectedItem as FilterOption)?.Id;
            if (customerId.HasValue) sales = sales.Where(s => s.CustomerId == customerId.Value);

            var cashierId = (_cashierFilter?.SelectedItem as FilterOption)?.Id;
            if (cashierId.HasValue && !CashierOnly) sales = sales.Where(s => s.CreatedBy == cashierId.Value);

            var payment = _paymentFilter?.Text;
            if (!string.IsNullOrWhiteSpace(payment) && payment != "All")
            {
                sales = sales.Where(s => string.Equals(s.PaymentMethod, payment, StringComparison.OrdinalIgnoreCase));
            }

            var status = _salesStatusFilter?.Text;
            if (string.IsNullOrWhiteSpace(status) || status == "All")
                status = _statusFilter?.EditValue?.ToString();
            if (!string.IsNullOrWhiteSpace(status) && status != "All")
            {
                sales = sales.Where(s => string.Equals(s.Status, status, StringComparison.OrdinalIgnoreCase));
            }

            var filtered = sales.OrderByDescending(s => s.SaleDate).ToList();
            UpdateSummary(filtered);

            var displayed = filtered.Take(MaxRows).ToList();
            await EnrichAsync(displayed, cancellationToken);
            return displayed;
        }

        /// <summary>Local preset/custom range converted to UTC bounds (SaleDate is UTC).</summary>
        private (DateTime? FromUtc, DateTime? ToUtcExclusive) PresetRangeUtc()
        {
            var today = DateTime.Today;
            return _preset switch
            {
                DatePreset.Today => (today.ToUniversalTime(), today.AddDays(1).ToUniversalTime()),
                DatePreset.ThisWeek => (today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).ToUniversalTime(),
                    today.AddDays(1).ToUniversalTime()),
                DatePreset.ThisMonth => (new DateTime(today.Year, today.Month, 1).ToUniversalTime(),
                    today.AddDays(1).ToUniversalTime()),
                DatePreset.Custom => (
                    _filterDateFrom?.Date.ToUniversalTime(),
                    _filterDateTo?.Date.AddDays(1).ToUniversalTime()),
                _ => (null, null)
            };
        }

        private void UpdateSummary(IReadOnlyList<Sale> filtered)
        {
            // Money totals exclude voided/draft/hold bills; the invoice
            // count is every bill matching the filters.
            var counted = filtered
                .Where(s => s.Status is "Completed" or "Returned" or "PartiallyReturned")
                .ToList();
            var total = counted.Sum(s => s.TotalAmount);
            _summary = (
                total,
                filtered.Count,
                counted.Count == 0 ? 0m : total / counted.Count,
                counted.Sum(s => s.DiscountAmount));
            UpdateSummaryLabels();
        }

        private void UpdateSummaryLabels()
        {
            if (_summaryTotalValue == null || IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(UpdateSummaryLabels));
                return;
            }
            _summaryTotalValue.Text = $"{_summary.Total:#,##0} Ks";
            _summaryCountValue.Text = _summary.Count.ToString("#,##0");
            _summaryAverageValue.Text = $"{_summary.Average:#,##0} Ks";
            _summaryDiscountValue.Text = $"{_summary.Discount:#,##0} Ks";
        }

        private async Task EnrichAsync(IReadOnlyList<Sale> displayed, CancellationToken cancellationToken)
        {
            foreach (var sale in displayed)
            {
                if (_customersById.TryGetValue(sale.CustomerId, out var customer))
                {
                    sale.CustomerName = customer.Name;
                    sale.CustomerPhone = customer.Phone;
                }
                if (sale.CreatedBy.HasValue && _usersById.TryGetValue(sale.CreatedBy.Value, out var cashier))
                    sale.CashierName = cashier.FullName ?? cashier.Username;
            }

            try
            {
                var counts = await _service.GetSaleItemCountsAsync(
                    displayed.Select(s => s.Id).ToList(), cancellationToken);
                if (counts != null)
                {
                    foreach (var sale in displayed)
                        sale.ItemCount = counts.TryGetValue(sale.Id, out var count) ? count : 0;
                }
            }
            catch
            {
                // Item counts are display-only; never block the list.
            }
        }

        protected override Task OnEditAsync(Sale entity) => OnViewDetailsAsync(entity);

        protected override Task DeleteAsync(int id, CancellationToken cancellationToken) => Task.CompletedTask;

        private async Task OpenSaleDialogAsync<TForm>() where TForm : Form
        {
            // Forms (and OLE-backed controls inside them, e.g. ComboBox
            // AutoComplete) must be created on the UI/STA thread.
            if (InvokeRequired)
            {
                await (Task)Invoke(new Func<Task>(OpenSaleDialogAsync<TForm>));
                return;
            }

            using var dialog = _serviceProvider.GetService<TForm>();
            if (dialog != null && dialog.ShowDialog(this) == DialogResult.OK)
                await LoadAsync();
        }

        private async Task OnViewDetailsAsync() => await OnViewDetailsAsync(SelectedEntity);

        private async Task OnViewDetailsAsync(Sale? sale)
        {
            if (sale == null) return;
            try
            {
                SetWaitCursor(true);
                var details = await _service.GetSaleDetailsAsync(sale.Id, CancellationToken);
                var productNames = await LoadProductNamesAsync();
                using var dialog = new SaleDetailDialog(
                    sale, details, productNames,
                    printReceipt: () => PrintReceiptAsync(sale),
                    processReturn: () => ProcessReturnAsync(sale, details, productNames));
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    await LoadAsync();
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load sale details: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task<IReadOnlyDictionary<int, string>> LoadProductNamesAsync()
        {
            try
            {
                var productService = _serviceProvider.GetService<IProductService>();
                var products = productService == null
                    ? null
                    : await productService.GetAllAsync(CancellationToken);
                return (products ?? Enumerable.Empty<Product>())
                    .GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First().Name);
            }
            catch
            {
                return new Dictionary<int, string>();
            }
        }

        private async Task OnReturnAsync()
        {
            var sale = SelectedEntity;
            if (sale == null)
            {
                ShowInfo("Please select a sale to return.");
                return;
            }
            if (await ProcessReturnAsync(sale, null, null))
                await LoadAsync();
        }

        /// <summary>Returns true when a return was processed.</summary>
        private async Task<bool> ProcessReturnAsync(
            Sale sale,
            IReadOnlyList<SaleDetail>? details,
            IReadOnlyDictionary<int, string>? productNames)
        {
            if (sale.Status is not ("Completed" or "PartiallyReturned"))
            {
                ShowInfo($"Cannot return a {sale.Status?.ToLower() ?? "unknown"} sale.");
                return false;
            }

            try
            {
                SetWaitCursor(true);
                details ??= await _service.GetSaleDetailsAsync(sale.Id, CancellationToken);
                productNames ??= await LoadProductNamesAsync();
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load sale details: {ex.Message}");
                return false;
            }
            finally
            {
                SetWaitCursor(false);
            }

            if (details.Count == 0)
            {
                ShowInfo("This sale has no items to return.");
                return false;
            }

            using var dialog = new SaleReturnDialog(sale, details, productNames);
            if (dialog.ShowDialog(this) != DialogResult.OK) return false;

            // POS standard: cashiers cannot refund; a manager must approve
            // with password/PIN unless the role holds sale.refund.
            var (allowed, _) = await PosUiGuard.EnsurePermissionAsync(
                this, _serviceProvider, PosPermissions.SaleRefund,
                $"Return on sale {InvoiceLabel(sale)} ({dialog.EstimatedRefund:#,##0} Ks)");
            if (!allowed)
            {
                ShowInfo("Return cancelled — manager approval is required.");
                return false;
            }

            try
            {
                SetWaitCursor(true);
                var created = await _service.ProcessReturnAsync(new SalesReturnRequest
                {
                    SaleId = sale.Id,
                    CustomerId = sale.CustomerId,
                    Reason = dialog.Reason,
                    RefundMethod = dialog.RefundMethod,
                    CreatedByUserId = Session?.CurrentUser?.Id,
                    Lines = dialog.Lines
                }, CancellationToken);
                ShowInfo($"Return {created.ReturnNo} processed. Refund: {created.TotalAmount:#,##0} Ks");
                return true;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to process return: {ex.Message}");
                return false;
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private static string InvoiceLabel(Sale sale) =>
            string.IsNullOrWhiteSpace(sale.InvoiceNo) ? $"#{sale.Id}" : sale.InvoiceNo;

        private async Task OnResumeDraftAsync()
        {
            try
            {
                SetWaitCursor(true);
                var drafts = await _saleTempService.GetAllAsync(CancellationToken);
                var draftList = drafts.Where(d => d.Status == "Draft").ToList();
                if (!draftList.Any())
                {
                    ShowInfo("No drafts available to resume.");
                    return;
                }

                using var selector = new DraftSelectorForm(draftList);
                if (selector.ShowDialog(this) != DialogResult.OK || selector.SelectedDraft == null)
                    return;

                var newSaleForm = _serviceProvider.GetRequiredService<NewSaleForm>();
                newSaleForm.SetDraft(selector.SelectedDraft);
                if (newSaleForm.ShowDialog(this) == DialogResult.OK)
                    await LoadAsync();
            }
            catch (Exception ex)
            {
                ShowError($"Failed to resume draft: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task OnVoidSaleAsync()
        {
            var sale = SelectedEntity;
            if (sale == null)
            {
                ShowInfo("Please select a sale to void.");
                return;
            }
            if (sale.Status == "Voided")
            {
                ShowInfo("This sale is already voided.");
                return;
            }
            if (sale.Status is "Returned" or "PartiallyReturned")
            {
                ShowInfo($"Cannot void a {sale.Status.ToLower()} sale. Process a return reversal instead.");
                return;
            }

            var reason = ShowInputBox(
                "Enter reason for voiding this sale:",
                "Void Sale",
                "Customer request");
            if (string.IsNullOrWhiteSpace(reason))
            {
                ShowInfo("Void cancelled - no reason provided.");
                return;
            }
            if (!ShowConfirm($"Are you sure you want to void sale {InvoiceLabel(sale)}?\n\nReason: {reason}"))
                return;

            // POS standard: cashiers cannot void; a manager must approve
            // with password/PIN unless the signed-in role holds sale.void.
            var (voidAllowed, _) = await PosUiGuard.EnsurePermissionAsync(
                this, _serviceProvider, PosPermissions.SaleVoid,
                $"Void sale {InvoiceLabel(sale)} ({sale.TotalAmount:N0} Ks) — {reason}");
            if (!voidAllowed)
            {
                ShowInfo("Void cancelled — manager approval is required.");
                return;
            }

            try
            {
                SetWaitCursor(true);
                var voidedSale = await _service.VoidSaleAsync(sale.Id, reason, CancellationToken);
                ShowInfo($"Sale {InvoiceLabel(voidedSale)} voided successfully.");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                ShowError($"Failed to void sale: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task OnPrintReceiptAsync()
        {
            var sale = SelectedEntity;
            if (sale == null)
            {
                ShowInfo("Please select a sale to print.");
                return;
            }
            await PrintReceiptAsync(sale);
        }

        private async Task PrintReceiptAsync(Sale sale)
        {
            try
            {
                SetWaitCursor(true);
                var reportService = _serviceProvider.GetRequiredService<IReportService>();
                var pdfBytes = await reportService.GenerateSaleReceiptAsync(sale.Id, CancellationToken);

                using var saveDialog = new SaveFileDialog
                {
                    Filter = "PDF Files (*.pdf)|*.pdf",
                    FileName = $"Receipt_{InvoiceLabel(sale).Replace("#", "Sale")}.pdf",
                    Title = "Save Receipt PDF"
                };
                if (saveDialog.ShowDialog(this) != DialogResult.OK) return;

                await File.WriteAllBytesAsync(saveDialog.FileName, pdfBytes, CancellationToken);
            }
            catch (Exception ex)
            {
                ShowError($"Failed to print receipt: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
                UpdateActionButtons();
            }
        }

        protected override async Task ExportCsvAsync()
        {
            var rows = (_grid.DataSource as SortableBindingList<Sale>)?.ToList()
                ?? new List<Sale>();
            if (rows.Count == 0)
            {
                ShowInfo("No data to export.");
                return;
            }

            using var dialog = new SaveFileDialog
            {
                Filter = "CSV Files (*.csv)|*.csv",
                FileName = $"Sales_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                SetWaitCursor(true);
                var csv = new StringBuilder();
                csv.AppendLine("Invoice No,Date,Customer,Phone,Cashier,Items,Subtotal,Discount,Tax,Total,Paid,Change,Payment Method,Status");
                foreach (var sale in rows)
                {
                    csv.AppendLine(string.Join(",", new[]
                    {
                        Csv(InvoiceLabel(sale)),
                        Csv(sale.SaleDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm")),
                        Csv(sale.CustomerName ?? "Walk-in"),
                        Csv(sale.CustomerPhone ?? string.Empty),
                        Csv(sale.CashierName ?? string.Empty),
                        sale.ItemCount.ToString(),
                        sale.SubTotal.ToString("0.##"),
                        sale.DiscountAmount.ToString("0.##"),
                        sale.TaxAmount.ToString("0.##"),
                        sale.TotalAmount.ToString("0.##"),
                        sale.PaidAmount.ToString("0.##"),
                        sale.ChangeAmount.ToString("0.##"),
                        Csv(sale.PaymentMethod ?? string.Empty),
                        Csv(sale.Status ?? string.Empty)
                    }));
                }
                // UTF-8 BOM so Myanmar customer names open correctly in Excel.
                await File.WriteAllTextAsync(dialog.FileName, csv.ToString(), new UTF8Encoding(true));
                ShowInfo($"Exported {rows.Count} sales to {dialog.FileName}");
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

        private static string Csv(string value) => $"\"{value.Replace("\"", "\"\"")}\"";

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                FormLocalizer.LanguageChanged -= UpdateSummaryLabels;
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Dialog for selecting a draft to resume.
    /// </summary>
    public class DraftSelectorForm : Form
    {
        public SaleTemp? SelectedDraft { get; private set; }

        private readonly DataGridView _grid = NativeGridHelper.CreateListGrid();
        private readonly NativeButton _okButton = new();
        private readonly NativeButton _cancelButton = new();

        public DraftSelectorForm(IEnumerable<SaleTemp> drafts)
        {
            this.Text = "Select Draft to Resume";
            this.Size = new Size(600, 400);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.Sizable;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(10)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));

            _grid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("Id", "Draft #", 80),
                NativeGridHelper.TextColumn("CustomerName", "Customer", 200),
                NativeGridHelper.TextColumn("SaleDate", "Date", 150),
                NativeGridHelper.TextColumn("TotalAmount", "Total", 120, "c2"),
                NativeGridHelper.TextColumn("Status", "Status", 100)
            });
            NativeGridHelper.FinalizeColumns<SaleTemp>(_grid);
            _grid.DataSource = new SortableBindingList<SaleTemp>(drafts);
            _grid.DoubleClick += (s, e) => { if (_grid.CurrentRow != null) AcceptSelection(); };

            var buttonPanel = new NativePanel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
            _okButton.Text = "Resume";
            _okButton.Location = new Point(10, 6);
            _okButton.Width = 140;
            _okButton.Height = 48;
            BrandTheme.StylePrimaryButton(_okButton);
            _okButton.Click += (s, e) => AcceptSelection();

            _cancelButton.Text = "Cancel";
            _cancelButton.Location = new Point(160, 6);
            _cancelButton.Width = 140;
            _cancelButton.Height = 48;
            BrandTheme.StyleGhostButton(_cancelButton);
            _cancelButton.Click += (s, e) => this.DialogResult = DialogResult.Cancel;

            buttonPanel.Controls.Add(_okButton);
            buttonPanel.Controls.Add(_cancelButton);

            layout.Controls.Add(_grid, 0, 0);
            layout.Controls.Add(buttonPanel, 0, 1);
            this.Controls.Add(layout);
            // Plain Form (not AsyncFormBase): localize explicitly.
            FormLocalizer.Localize(this);
        }

        private void AcceptSelection()
        {
            var row = _grid.CurrentRow?.DataBoundItem as SaleTemp;
            if (row != null)
            {
                SelectedDraft = row;
                this.DialogResult = DialogResult.OK;
            }
        }
    }
}
