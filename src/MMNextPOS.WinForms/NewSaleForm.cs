using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Reports;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Dialog for creating a new sale with line items, with SaleTemp integration for live draft/hold/resume.
    /// </summary>
    public class NewSaleForm : AsyncFormBase
    {
        private readonly ISalesService _salesService;
        private readonly ISaleTempService _saleTempService;
        private readonly IProductService _productService;
        private readonly ICustomerService _customerService;
        private readonly ICompanyService _companyService;
        private readonly ITranslationService _translationService;
        private readonly IReceiptPrintRouter? _printRouter;
        // POS-standards checkout wiring (split tender, loyalty, manager
        // approval, cash shift). Optional so existing constructions/tests
        // keep working; DI supplies them in the app.
        private readonly ISplitPaymentService? _splitPaymentService;
        private readonly ILoyaltyService? _loyaltyService;
        private readonly IPosSecurityService? _posSecurityService;
        private readonly IUserSession? _userSession;
        private readonly IServiceProvider? _serviceProvider;
        private readonly ICashShiftRepository? _cashShiftRepo;
        private readonly ICategoryService? _categoryService;

        // UI Controls
        private NativeLookUpEdit _customerLookup = null!;
        private DataGridView _detailsGrid = null!;
        private NativeButton _addLineButton = null!;
        private NativeButton _removeLineButton = null!;
        private NativeButton _saveButton = null!;
        private NativeButton _cancelButton = null!;
        private NativeButton _holdButton = null!;
        private NativeButton _printButton = null!;
        private NativeLabel _totalLabel = null!;
        private NativeSpinEdit _tenderedEdit = null!;
        private NativeComboBoxEdit _paymentMethodCombo = null!;
        private NativeLabel _changeDueLabel = null!;
        private NativeSpinEdit _discountPercentEdit = null!;
        private NativeLabel _loyaltyLabel = null!;
        private NativeSpinEdit _loyaltyRedeemEdit = null!;
        private NativeButton _splitTenderButton = null!;
        private NativeLabel _splitSummaryLabel = null!;
        private IReadOnlyList<Tender>? _splitTenders;
        private List<Customer> _customers = new();
        private int _lastCompletedSaleId = 0;
        private NativeLookUpEdit _productLookup = null!;
        private NativeProgressBar _progressBar = null!;
        private BindingList<SaleDetailViewModel> _lineItems = new();

        // Cache for products (for lookup)
        private List<Product> _allProducts = new();

        // Commercial POS product tiles + category tabs (right of the cart).
        // _selectedCategoryId: null = All, -1 = Uncategorized, else Categories.Id.
        private FlowLayoutPanel _categoryTabsPanel = null!;
        private FlowLayoutPanel _productTilesPanel = null!;
        private NativeLabel _tileCountLabel = null!;
        private List<Category> _categories = new();
        private int? _selectedCategoryId;

        // Cart feedback: brief row highlight + total pulse on add.
        private int? _highlightedProductId;
        private System.Windows.Forms.Timer? _highlightTimer;
        private System.Windows.Forms.Timer? _totalPulseTimer;
        private int _totalPulseStep;

        // Debounce timer for in-memory product search filter
        private System.Windows.Forms.Timer _searchDebounceTimer = null!;
        private string _lastSearchText = string.Empty;
        private string _searchMethod = "Contains";
        // Suppresses ApplyInMemoryProductFilter while we programmatically clear the editor.
        private bool _suppressSearch;

        // SaleTemp integration
        private SaleTemp? _currentDraft = null;
        private bool _isResumingDraft = false;

        public NewSaleForm(
            ISalesService salesService,
            ISaleTempService saleTempService,
            IProductService productService,
            ICustomerService customerService,
            ICompanyService companyService,
            ITranslationService translationService,
            IReceiptPrintRouter? printRouter = null,
            ISplitPaymentService? splitPaymentService = null,
            ILoyaltyService? loyaltyService = null,
            IPosSecurityService? posSecurityService = null,
            IUserSession? userSession = null,
            IServiceProvider? serviceProvider = null,
            ICashShiftRepository? cashShiftRepo = null,
            ICategoryService? categoryService = null)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _saleTempService = saleTempService ?? throw new ArgumentNullException(nameof(saleTempService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
            _companyService = companyService ?? throw new ArgumentNullException(nameof(companyService));
            _translationService = translationService ?? throw new ArgumentNullException(nameof(translationService));
            _printRouter = printRouter;
            _splitPaymentService = splitPaymentService;
            _loyaltyService = loyaltyService;
            _posSecurityService = posSecurityService;
            _userSession = userSession;
            _serviceProvider = serviceProvider;
            _cashShiftRepo = cashShiftRepo;
            _categoryService = categoryService;

            InitializeComponent();
            this.Load += async (s, e) => await LoadReferenceDataAsync();

            // Debounce timer for in-memory product search filter (~250ms)
            _searchDebounceTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _searchDebounceTimer.Tick += (s, e) =>
            {
                _searchDebounceTimer.Stop();
                ApplyInMemoryProductFilter();
            };
        }

        // Overload for resuming a draft
        public NewSaleForm(
            ISalesService salesService,
            ISaleTempService saleTempService,
            IProductService productService,
            ICustomerService customerService,
            ICompanyService companyService,
            ITranslationService translationService,
            SaleTemp draft) : this(salesService, saleTempService, productService, customerService, companyService, translationService)
        {
            _currentDraft = draft ?? throw new ArgumentNullException(nameof(draft));
            _isResumingDraft = true;
        }

        /// <summary>
        /// Sets the draft to resume after the form is created.
        /// </summary>
        public void SetDraft(SaleTemp draft)
        {
            _currentDraft = draft ?? throw new ArgumentNullException(nameof(draft));
            _isResumingDraft = true;

            // If the form is already loaded, load the draft immediately
            if (IsHandleCreated)
            {
                _ = LoadDraftAsync();
            }
        }

        private void InitializeComponent()
        {
            this.Text = "New Sale";
            this.Size = new Size(1280, 820);
            this.MinimumSize = new Size(1024, 680);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.KeyPreview = true;
            this.BackColor = BrandTheme.Cream;
            this.ForeColor = BrandTheme.Text;

            // Main layout
            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 7,
                Padding = new Padding(16, 14, 16, 10)
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));   // Header (touch search)
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // Grid
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));   // Line buttons (Add/Remove)
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));   // Total
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));  // Payment (+ discount/loyalty/split/quick cash)
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));   // Buttons
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));   // Progress bar

            // Header panel (Customer + Product search)
            var headerPanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8)
            };

            var customerLabel = new NativeLabel
            {
                Text = "Customer:",
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleLeft
            };

            _customerLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 14, 16, 14),
                Font = new Font(BrandTheme.FontFamily, 12F),
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select customer...",
                    SearchMode = NativeSearchMode.AutoFilter,
                    AutoSearchColumnIndex = 0
                }
            };
            _customerLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Name", "Name"));
            _customerLookup.ToolTip = "Select a customer for this sale";
            _customerLookup.EditValueChanged += (s, e) => RefreshLoyaltyLabel();
            _customerLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Phone", "Phone"));

            var productSearchLabel = new NativeLabel
            {
                Text = "Product:",
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleLeft
            };

            _productLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 14, 0, 14),
                Font = new Font(BrandTheme.FontFamily, 12F),
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Type product name or SKU...",
                    SearchMode = NativeSearchMode.AutoFilter,
                    AutoSearchColumnIndex = 0,
                    ImmediatePopup = false
                }
            };
            _productLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Name", "Product"));
            _productLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Sku", "SKU"));
            _productLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Barcode", "Barcode"));
            _productLookup.TextChanged += (s, e) =>
            {
                if (_suppressSearch) return;
                // Debounced in-memory filter on text change
                RestartSearchDebounce();
            };
            BrandTheme.StyleInput(_customerLookup);
            BrandTheme.StyleInput(_productLookup);
            // Responsive header: labels fixed, both lookups share the
            // remaining width at any window size.
            var headerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(16, 0, 16, 0),
                BackColor = BrandTheme.Surface
            };
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            headerLayout.Controls.Add(customerLabel, 0, 0);
            headerLayout.Controls.Add(_customerLookup, 1, 0);
            headerLayout.Controls.Add(productSearchLabel, 2, 0);
            headerLayout.Controls.Add(_productLookup, 3, 0);
            headerPanel.Controls.Add(headerLayout);

            // Details Grid (native DataGridView; Qty/Unit Price editable,
            // everything else read-only, as with the old spin editors)
            _detailsGrid = NativeGridHelper.CreateEditableGrid();
            _detailsGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("ProductName", "Product", 250),
                NativeGridHelper.TextColumn("Sku", "SKU", 100),
                NativeGridHelper.MakeEditable(NativeGridHelper.TextColumn("Quantity", "Qty", 70)),
                NativeGridHelper.MakeEditable(NativeGridHelper.TextColumn("UnitPrice", "Unit Price", 100, "c2")),
                NativeGridHelper.TextColumn("LineTotal", "Line Total", 120, "c2"),
                NativeGridHelper.TextColumn("AvailableStock", "Stock", 70)
            });
            _detailsGrid.CellValueChanged += DetailsView_CellValueChanged;
            _detailsGrid.CellFormatting += DetailsGrid_CellFormatting;
            _detailsGrid.DataSource = _lineItems;

            // Product tiles + category tabs (commercial POS): tap a tile to
            // add it to the cart; tabs filter by category, the search box
            // above filters tiles too. Cart stays on the left.
            var tilePanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(8, 0, 0, 0)
            };
            var tileLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(10, 8, 10, 6),
                BackColor = BrandTheme.Surface
            };
            tileLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));  // Header
            tileLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));  // Category tabs
            tileLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // Tiles
            tileLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));  // Count
            var tileHeader = new NativeLabel
            {
                Text = _translationService.GetText("Products"),
                Font = new Font(BrandTheme.FontFamily, 12, FontStyle.Bold),
                ForeColor = BrandTheme.PrimaryText,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            _categoryTabsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoScroll = true,
                BackColor = BrandTheme.Surface,
                Padding = new Padding(0, 2, 0, 2)
            };
            _productTilesPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                AutoScroll = true,
                BackColor = BrandTheme.Surface,
                Padding = new Padding(0, 4, 0, 4)
            };
            _tileCountLabel = new NativeLabel
            {
                Text = string.Empty,
                Font = new Font(BrandTheme.FontFamily, 9),
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            tileLayout.Controls.Add(tileHeader, 0, 0);
            tileLayout.Controls.Add(_categoryTabsPanel, 0, 1);
            tileLayout.Controls.Add(_productTilesPanel, 0, 2);
            tileLayout.Controls.Add(_tileCountLabel, 0, 3);
            tilePanel.Controls.Add(tileLayout);

            var cartTilesSplit = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0)
            };
            cartTilesSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
            cartTilesSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
            var cartCard = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 8, 0),
                Padding = new Padding(10)
            };
            cartCard.Controls.Add(_detailsGrid);
            cartTilesSplit.Controls.Add(cartCard, 0, 0);
            cartTilesSplit.Controls.Add(tilePanel, 1, 0);
            _productTilesPanel.Resize += (s, e) => FitProductTiles();

            // Buttons for adding/removing lines (placed in mainLayout row 2)
            var lineButtonsPanel = new Panel
            {
                Dock = DockStyle.Fill
            };

            _addLineButton = new NativeButton
            {
                Text = "Add Product",
                Location = new Point(10, 10),
                Width = 170,
                Height = 52
            };
            BrandTheme.StyleSecondaryButton(_addLineButton);
            _addLineButton.ToolTip = "Add a product line to the sale";
            _addLineButton.Click += async (s, e) => await AddProductLineAsync();

            _removeLineButton = new NativeButton
            {
                Text = "Remove Line",
                Location = new Point(190, 6),
                Width = 170,
                Height = 52
            };
            BrandTheme.StyleDangerOutlineButton(_removeLineButton);
            _removeLineButton.ToolTip = "Remove the selected product line";
            _removeLineButton.Click += (s, e) => RemoveSelectedLine();

            lineButtonsPanel.Controls.Add(_addLineButton);
            lineButtonsPanel.Controls.Add(_removeLineButton);

            // Total label panel
            var totalPanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 4),
                Padding = new Padding(16, 6, 16, 6)
            };

            totalPanel.Controls.Add(new Panel
            {
                Dock = DockStyle.Left,
                Width = 8,
                BackColor = BrandTheme.Accent,
                Margin = Padding.Empty
            });
            _totalLabel = new NativeLabel
            {
                Text = "Total: 0.00",
                Appearance = { Font = BrandTheme.TotalFont, ForeColor = BrandTheme.PrimaryText },
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            totalPanel.Controls.Add(_totalLabel);

            // Payment panel
            var paymentPanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 4)
            };
            var tenderedLabel = new NativeLabel
            {
                Text = "Tendered:",
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Location = new Point(10, 12),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(70, 22)
            };
            _tenderedEdit = new NativeSpinEdit
            {
                Location = new Point(85, 8),
                Width = 170,
                Height = 52,
                Properties = { MinValue = 0, MaxValue = 99999999, Increment = 0.01m }
            };
            var methodLabel = new NativeLabel
            {
                Text = "Method:",
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Location = new Point(215, 12),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(55, 22)
            };
            _paymentMethodCombo = new NativeComboBoxEdit
            {
                Location = new Point(275, 8),
                Width = 130,
                Height = 30,
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            _paymentMethodCombo.Properties.Items.AddRange(new[] { "Cash", "Card", "Bank Transfer", "QR", "Credit" });
            _paymentMethodCombo.SelectedIndex = 0;
            var changeLabel = new NativeLabel
            {
                Text = "Change due:",
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Location = new Point(415, 12),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(75, 22)
            };
            _changeDueLabel = new NativeLabel
            {
                Text = "0.00",
                Location = new Point(495, 8),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(100, 22),
                Appearance = { Font = new Font(BrandTheme.FontFamily, 13, FontStyle.Bold), ForeColor = BrandTheme.PrimaryText },
                BackColor = BrandTheme.Surface
            };
            _tenderedEdit.EditValueChanged += (s, e) => UpdateChangeDue();
            _paymentMethodCombo.SelectedIndexChanged += (s, e) => UpdateChangeDue();

            BrandTheme.StyleInput(_tenderedEdit);
            BrandTheme.StyleInput(_paymentMethodCombo);
            paymentPanel.Controls.Add(tenderedLabel);
            paymentPanel.Controls.Add(_tenderedEdit);
            paymentPanel.Controls.Add(methodLabel);
            paymentPanel.Controls.Add(_paymentMethodCombo);
            paymentPanel.Controls.Add(changeLabel);
            paymentPanel.Controls.Add(_changeDueLabel);

            // Second payment row: bill discount %, loyalty redeem, split tender.
            var discountLabel = new NativeLabel
            {
                Text = "Discount %:",
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Location = new Point(10, 60),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(85, 22)
            };
            _discountPercentEdit = new NativeSpinEdit
            {
                Location = new Point(100, 56),
                Width = 80,
                Height = 30,
                Properties = { MinValue = 0, MaxValue = 100, Increment = 1, IsFloatValue = true },
                ToolTip = "Bill discount percent. Over 10% needs manager approval."
            };
            _discountPercentEdit.EditValueChanged += (s, e) => UpdateTotal();
            BrandTheme.StyleInput(_discountPercentEdit);

            _loyaltyLabel = new NativeLabel
            {
                Text = "Loyalty: -",
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ForeColor = BrandTheme.PrimaryText,
                BackColor = BrandTheme.Surface,
                Location = new Point(190, 60),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(150, 22)
            };
            var redeemLabel = new NativeLabel
            {
                Text = "Redeem pts:",
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Location = new Point(345, 60),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(85, 22)
            };
            _loyaltyRedeemEdit = new NativeSpinEdit
            {
                Location = new Point(435, 56),
                Width = 90,
                Height = 30,
                Properties = { MinValue = 0, MaxValue = 1000000, Increment = 100 },
                ToolTip = "Loyalty points to redeem (min 100, max 20% of bill)"
            };
            _loyaltyRedeemEdit.EditValueChanged += (s, e) => UpdateTotal();
            BrandTheme.StyleInput(_loyaltyRedeemEdit);

            _splitTenderButton = new NativeButton
            {
                Text = "Split Payment",
                Location = new Point(535, 48),
                Width = 170,
                Height = 52,
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ToolTip = "Pay with several methods (e.g. KBZPay + Cash)"
            };
            BrandTheme.StyleSecondaryButton(_splitTenderButton);
            _splitTenderButton.Click += (s, e) => OpenSplitTenderDialog();

            var clearSplitButton = new NativeButton
            {
                Text = "✕",
                Location = new Point(715, 48),
                Width = 52,
                Height = 52,
                ToolTip = "Clear split payment (back to single tender)"
            };
            BrandTheme.StyleGhostButton(clearSplitButton);
            clearSplitButton.Click += (s, e) =>
            {
                _splitTenders = null;
                RefreshSplitSummary();
                UpdateChangeDue();
            };

            _splitSummaryLabel = new NativeLabel
            {
                Text = string.Empty,
                Font = new Font(BrandTheme.FontFamily, 9, FontStyle.Bold),
                ForeColor = BrandTheme.PrimaryText,
                BackColor = BrandTheme.Surface,
                Location = new Point(1064, 60),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(170, 22)
            };

            // Quick cash keys (commercial POS): one tap sets tendered.
            var quickCashLabel = new NativeLabel
            {
                Text = "Quick Cash:",
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Location = new Point(10, 112),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(85, 22)
            };
            paymentPanel.Controls.Add(quickCashLabel);
            var quickAmounts = new[] { 1000m, 5000m, 10000m, 20000m, 50000m, 100000m };
            for (var qi = 0; qi < quickAmounts.Length; qi++)
            {
                var amount = quickAmounts[qi];
                var quickButton = new NativeButton
                {
                    Text = amount.ToString("N0"),
                    Location = new Point(100 + qi * 112, 104),
                    Width = 104,
                    Height = 48,
                    Font = BrandTheme.TouchButtonFont,
                    ToolTip = "Set tendered amount"
                };
                BrandTheme.StyleSecondaryButton(quickButton);
                quickButton.Click += (s, e) => { _tenderedEdit.Value = amount; UpdateChangeDue(); };
                paymentPanel.Controls.Add(quickButton);
            }
            var exactButton = new NativeButton
            {
                Text = "Exact",
                Location = new Point(1130, 104),
                Width = 104,
                Height = 48,
                Font = BrandTheme.TouchButtonFont,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                ToolTip = "Tender the exact total"
            };
            BrandTheme.StylePrimaryButton(exactButton);
            exactButton.Click += (s, e) => { _tenderedEdit.Value = Math.Min(NetDueAmount(), _tenderedEdit.Properties.MaxValue); UpdateChangeDue(); };
            paymentPanel.Controls.Add(exactButton);

            paymentPanel.Controls.Add(discountLabel);
            paymentPanel.Controls.Add(_discountPercentEdit);
            paymentPanel.Controls.Add(_loyaltyLabel);
            paymentPanel.Controls.Add(redeemLabel);
            paymentPanel.Controls.Add(_loyaltyRedeemEdit);
            paymentPanel.Controls.Add(_splitTenderButton);
            paymentPanel.Controls.Add(clearSplitButton);
            paymentPanel.Controls.Add(_splitSummaryLabel);

            // Bottom buttons
            var buttonPanel = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };

            _saveButton = new NativeButton
            {
                Text = "💰 PAY / Save Sale",
                Location = new Point(10, 10),
                Width = 240,
                Height = 56
            };
            BrandTheme.StylePayButton(_saveButton);
            _saveButton.ToolTip = "Save the current sale";
            _saveButton.Click += async (s, e) => await SaveSaleAsync();

            _holdButton = new NativeButton
            {
                Text = "⏸ Hold Draft",
                Location = new Point(262, 10),
                Width = 170,
                Height = 56
            };
            _holdButton.Font = BrandTheme.TouchButtonFont;
            BrandTheme.StyleWarningButton(_holdButton);
            _holdButton.ToolTip = "Hold the current draft for later resumption";
            _holdButton.Click += async (s, e) => await HoldDraftAsync();

            _printButton = new NativeButton
            {
                Text = "🖨 Print Receipt",
                Location = new Point(842, 10),
                Width = 190,
                Height = 56,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Enabled = false
            };
            _printButton.Font = BrandTheme.TouchButtonFont;
            BrandTheme.StyleSecondaryButton(_printButton);
            _printButton.ToolTip = "Print a receipt for the current sale";
            _printButton.Click += async (s, e) => await PrintReceiptAsync();

            _cancelButton = new NativeButton
            {
                Text = "✕ Cancel / Void",
                Location = new Point(1044, 10),
                Width = 190,
                Height = 56,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _cancelButton.Font = BrandTheme.TouchButtonFont;
            BrandTheme.StyleDangerButton(_cancelButton);
            _cancelButton.ToolTip = "Cancel the current sale and close the form";
            _cancelButton.Click += (s, e) => this.DialogResult = DialogResult.Cancel;

            buttonPanel.Controls.Add(_saveButton);
            buttonPanel.Controls.Add(_holdButton);
            buttonPanel.Controls.Add(_printButton);
            buttonPanel.Controls.Add(_cancelButton);

            // Progress indicator - placed in its own row in mainLayout
            _progressBar = new NativeProgressBar
            {
                Dock = DockStyle.Bottom,
                Height = 18,
                ForeColor = BrandTheme.PrimaryText,
                BackColor = BrandTheme.CreamAlt
            };

            // Assemble
            mainLayout.Controls.Add(headerPanel, 0, 0);
            mainLayout.Controls.Add(cartTilesSplit, 0, 1);
            mainLayout.Controls.Add(lineButtonsPanel, 0, 2);
            mainLayout.Controls.Add(totalPanel, 0, 3);
            mainLayout.Controls.Add(paymentPanel, 0, 4);
            mainLayout.Controls.Add(buttonPanel, 0, 5);
            mainLayout.Controls.Add(_progressBar, 0, 6);

            this.Controls.Add(mainLayout);
        }

        private async Task LoadReferenceDataAsync()
        {
            try
            {
                ShowProgress("Loading reference data...");
                SetWaitCursor(true);

                // Load customers
                var customers = await _customerService.GetAllAsync(CancellationToken);
                _customers = customers.ToList();
                _customerLookup.Properties.DataSource = customers;
                RefreshLoyaltyLabel();

                // Load products for lookup (active only, so memory filter matches DB search)
                _allProducts = (await _productService.GetAllAsync(CancellationToken))
                    .Where(p => p.IsActive)
                    .ToList();
                BindProductLookup();

                // Categories for the tile tabs. Optional: without the
                // service (or if it fails) tiles still work under "All".
                if (_categoryService != null)
                {
                    try
                    {
                        _categories = (await _categoryService.GetAllAsync(CancellationToken))
                            .Where(c => c.IsActive)
                            .OrderBy(c => c.DisplayOrder)
                            .ThenBy(c => c.Name)
                            .ToList();
                    }
                    catch
                    {
                        _categories = new List<Category>();
                    }
                }
                BuildCategoryTabs();
                RefreshProductTiles();

                // Load company search method preference
                var company = await _companyService.GetAllAsync(CancellationToken);
                var activeCompany = company.FirstOrDefault(c => c.IsActive);
                _searchMethod = activeCompany?.SearchMethod ?? "Contains";

                // If resuming a draft, load it
                if (_isResumingDraft && _currentDraft != null)
                {
                    await LoadDraftAsync();
                }
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load reference data: {ex.Message}");
            }
            finally
            {
                HideProgress();
                SetWaitCursor(false);
            }
        }

        private Task LoadDraftAsync()
        {
            if (_currentDraft == null) return Task.CompletedTask;

            try
            {
                ShowProgress("Loading draft...");
                SetWaitCursor(true);

                // Load customer
                if (_currentDraft.CustomerId.HasValue)
                {
                    _customerLookup.EditValue = _currentDraft.CustomerId.Value;
                }

                // Load sale temp details (would need a detail service - for now we'll simulate)
                // In a real implementation, you'd load from SaleTempDetail table
                // For now, we'll just set the basic info

                _totalLabel.Text = $"Total: {_currentDraft.NetAmount:C2}";
                _printButton.Enabled = true;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load draft: {ex.Message}");
            }
            finally
            {
                HideProgress();
                SetWaitCursor(false);
            }
            return Task.CompletedTask;
        }

        private void RestartSearchDebounce()
        {
            _searchDebounceTimer.Stop();
            _searchDebounceTimer.Start();
        }

        private void ApplyInMemoryProductFilter()
        {
            var text = _productLookup.Text?.Trim() ?? string.Empty;
            if (text == _lastSearchText) return;
            _lastSearchText = text;

            if (string.IsNullOrWhiteSpace(text))
            {
                // Reset to full list
                _productLookup.Properties.DataSource = _allProducts;
                RefreshProductTiles();
                return;
            }

            var useStartsWith = string.Equals(_searchMethod, "StartsWith", StringComparison.OrdinalIgnoreCase);

            var matches = _allProducts.Where(p =>
            {
                var name = p.Name ?? string.Empty;
                var sku = p.Sku ?? string.Empty;
                var barcode = p.Barcode ?? string.Empty;

                if (useStartsWith)
                {
                    return name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ||
                           sku.StartsWith(text, StringComparison.OrdinalIgnoreCase) ||
                           barcode.StartsWith(text, StringComparison.OrdinalIgnoreCase);
                }
                return name.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                       sku.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                       barcode.Contains(text, StringComparison.OrdinalIgnoreCase);
            }).ToList();

            _productLookup.Properties.DataSource = matches;
            RefreshProductTiles();
        }

        /// <summary>
        /// Category tabs above the product tiles: All, one per active
        /// category that has products, plus Uncategorized when needed.
        /// </summary>
        private void BuildCategoryTabs()
        {
            _categoryTabsPanel.SuspendLayout();
            foreach (Control old in _categoryTabsPanel.Controls.Cast<Control>().ToList())
                old.Dispose();
            _categoryTabsPanel.Controls.Clear();

            AddCategoryTab(_translationService.GetText("All"), null);
            foreach (var category in _categories)
            {
                if (_allProducts.Any(p => p.CategoryId == category.Id))
                    AddCategoryTab(category.Name, category.Id);
            }
            if (_allProducts.Any(p => p.CategoryId == null))
                AddCategoryTab(_translationService.GetText("Uncategorized"), -1);

            _categoryTabsPanel.ResumeLayout();
        }

        private void AddCategoryTab(string text, int? categoryId)
        {
            var tab = new NativeButton
            {
                Text = text,
                Height = 48,
                AutoSize = true,
                MinimumSize = new Size(84, 44),
                Margin = new Padding(0, 0, 6, 0),
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ToolTip = text
            };
            if (_selectedCategoryId == categoryId)
                BrandTheme.StylePrimaryButton(tab);
            else
                BrandTheme.StyleSecondaryButton(tab);
            tab.Click += (s, e) =>
            {
                _selectedCategoryId = categoryId;
                BuildCategoryTabs();
                RefreshProductTiles();
            };
            _categoryTabsPanel.Controls.Add(tab);
        }

        /// <summary>
        /// Rebuilds the product tiles for the selected category and the
        /// current search text. Capped so a huge catalogue stays fast;
        /// tapping a tile adds the product to the cart (same path as
        /// search + Add Product).
        /// </summary>
        private void RefreshProductTiles()
        {
            if (_productTilesPanel == null || _tileCountLabel == null)
                return;

            var text = _productLookup?.Text?.Trim() ?? string.Empty;
            var useStartsWith = string.Equals(_searchMethod, "StartsWith", StringComparison.OrdinalIgnoreCase);
            var filtered = _allProducts.Where(p =>
            {
                if (_selectedCategoryId == -1 && p.CategoryId != null)
                    return false;
                if (_selectedCategoryId is int categoryId && categoryId != -1 && p.CategoryId != categoryId)
                    return false;
                if (string.IsNullOrWhiteSpace(text))
                    return true;
                var name = p.Name ?? string.Empty;
                var sku = p.Sku ?? string.Empty;
                var barcode = p.Barcode ?? string.Empty;
                return useStartsWith
                    ? name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ||
                      sku.StartsWith(text, StringComparison.OrdinalIgnoreCase) ||
                      barcode.StartsWith(text, StringComparison.OrdinalIgnoreCase)
                    : name.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                      sku.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                      barcode.Contains(text, StringComparison.OrdinalIgnoreCase);
            }).OrderBy(p => p.Name).ToList();

            const int maxTiles = 200;
            _productTilesPanel.SuspendLayout();
            foreach (Control old in _productTilesPanel.Controls.Cast<Control>().ToList())
                old.Dispose();
            _productTilesPanel.Controls.Clear();

            foreach (var product in filtered.Take(maxTiles))
            {
                var captured = product;
                var productName = captured.Name ?? string.Empty;
                var displayName = productName.Length > 34
                    ? productName.Substring(0, 34) + "…"
                    : productName;
                var tile = new ProductTileButton
                {
                    Text = $"{displayName}\n{captured.Price:N0}  ·  {_translationService.GetText("Stock")} {captured.StockQuantity}",
                    TileName = displayName,
                    PriceText = $"{captured.Price:N0} Ks",
                    StockText = $"{_translationService.GetText("Stock")} {captured.StockQuantity}",
                    StockState = captured.StockQuantity <= 0
                        ? ProductTileButton.State.OutOfStock
                        : captured.MinStockAlertLevel.HasValue &&
                          captured.StockQuantity < captured.MinStockAlertLevel.Value
                            ? ProductTileButton.State.LowStock
                            : ProductTileButton.State.InStock,
                    Width = 158,
                    Height = 96,
                    Margin = new Padding(0, 0, 8, 8),
                    ToolTip = $"{captured.Name} ({captured.Sku})"
                };
                tile.Click += (s, e) => AddProductToLine(captured);
                _productTilesPanel.Controls.Add(tile);
            }
            _productTilesPanel.ResumeLayout();
            FitProductTiles();

            _tileCountLabel.Text = filtered.Count == 0
                ? _translationService.GetText("No products match. Pick another category or clear the search.")
                : filtered.Count > maxTiles
                    ? string.Format(_translationService.GetText("Showing {0} of {1} — search or pick a category to narrow down."), maxTiles, filtered.Count)
                    : string.Format(_translationService.GetText("{0} products — tap a tile to add it to the sale."), filtered.Count);
        }

        /// <summary>
        /// Tiles stretch to fill the panel width (2-4 columns depending
        /// on window size) instead of leaving a ragged right edge.
        /// </summary>
        private void FitProductTiles()
        {
            if (_productTilesPanel == null || _productTilesPanel.Controls.Count == 0)
                return;
            var available = _productTilesPanel.ClientSize.Width
                - _productTilesPanel.Padding.Left - _productTilesPanel.Padding.Right
                - SystemInformation.VerticalScrollBarWidth - 4;
            if (available < 140)
                return;
            var columns = Math.Max(1, (available + 8) / 166);
            var tileWidth = (available - (columns - 1) * 8) / columns;
            foreach (Control control in _productTilesPanel.Controls)
            {
                if (control is ProductTileButton tile && Math.Abs(tile.Width - tileWidth) > 1)
                    tile.Width = tileWidth;
            }
        }

        private async Task AddProductLineAsync()
        {
            var searchText = _productLookup.Text?.Trim();
            if (string.IsNullOrEmpty(searchText))
            {
                ShowInfo("Please enter a product name or SKU to search.");
                return;
            }

            // First try exact barcode match (Enter with barcode input)
            var barcodeMatch = await _productService.GetByBarcodeAsync(searchText, CancellationToken);
            if (barcodeMatch != null)
            {
                AddProductToLine(barcodeMatch);
                ClearProductLookup();
                return;
            }

            // Fall back to in-memory filtered search
            var useStartsWith = string.Equals(_searchMethod, "StartsWith", StringComparison.OrdinalIgnoreCase);
            var matches = _allProducts.Where(p =>
            {
                var name = p.Name ?? string.Empty;
                var sku = p.Sku ?? string.Empty;
                var barcode = p.Barcode ?? string.Empty;

                if (useStartsWith)
                {
                    return name.StartsWith(searchText, StringComparison.OrdinalIgnoreCase) ||
                           sku.StartsWith(searchText, StringComparison.OrdinalIgnoreCase) ||
                           barcode.StartsWith(searchText, StringComparison.OrdinalIgnoreCase);
                }
                return name.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
                       sku.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
                       barcode.Contains(searchText, StringComparison.OrdinalIgnoreCase);
            }).ToList();

            if (!matches.Any())
            {
                ShowInfo($"No product found matching '{searchText}'.");
                return;
            }

            Product selectedProduct;
            if (matches.Count == 1)
            {
                selectedProduct = matches[0];
            }
            else
            {
                // Show selection dialog
                using var selector = new ProductSelectorForm(matches);
                if (selector.ShowDialog(this) != DialogResult.OK || selector.SelectedProduct == null)
                    return;
                selectedProduct = selector.SelectedProduct;
            }

            AddProductToLine(selectedProduct);
            ClearProductLookup();
            NativeGridHelper.BestFitColumns(_detailsGrid);
            UpdateTotal();
        }

        /// <summary>
        /// Clears the product lookup editor without triggering the debounced in-memory filter.
        /// </summary>
        private void ClearProductLookup()
        {
            _searchDebounceTimer.Stop();
            _suppressSearch = true;
            _productLookup.EditValue = null;
            _productLookup.Text = string.Empty;
            _suppressSearch = false;
            _lastSearchText = string.Empty;
            _productLookup.Properties.DataSource = _allProducts;
            RefreshProductTiles();
        }

        private void AddProductToLine(Product product)
        {
            // Check if already in lines
            var existing = _lineItems.FirstOrDefault(l => l.ProductId == product.Id);
            if (existing != null)
            {
                existing.Quantity++;
                _detailsGrid.Refresh();
                UpdateTotal();
                HighlightCartLine(product.Id);
                return;
            }

            // Add new line
            var line = new SaleDetailViewModel
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Sku = product.Sku,
                Quantity = 1,
                UnitPrice = product.Price,
                OriginalUnitPrice = product.Price,
                AvailableStock = product.StockQuantity
            };

            _lineItems.Add(line);
            _productLookup.EditValue = null;
            NativeGridHelper.BestFitColumns(_detailsGrid);
            UpdateTotal();
            HighlightCartLine(product.Id);
        }

        /// <summary>
        /// Selects the just-added cart row, flashes it briefly and
        /// pulses the total, so a tile tap is visibly confirmed.
        /// </summary>
        private void HighlightCartLine(int productId)
        {
            _highlightedProductId = productId;
            foreach (DataGridViewRow row in _detailsGrid.Rows)
            {
                if (row.DataBoundItem is SaleDetailViewModel line && line.ProductId == productId)
                {
                    _detailsGrid.ClearSelection();
                    row.Selected = true;
                    if (row.Cells.Count > 0)
                        _detailsGrid.CurrentCell = row.Cells[0];
                    _detailsGrid.FirstDisplayedScrollingRowIndex = row.Index;
                    break;
                }
            }
            _detailsGrid.Invalidate();

            _highlightTimer?.Stop();
            _highlightTimer ??= new System.Windows.Forms.Timer { Interval = 650 };
            _highlightTimer.Tick -= HighlightTimer_Tick;
            _highlightTimer.Tick += HighlightTimer_Tick;
            _highlightTimer.Start();
            PulseTotal();
        }

        private void HighlightTimer_Tick(object? sender, EventArgs e)
        {
            _highlightTimer?.Stop();
            _highlightedProductId = null;
            if (!IsDisposed)
                _detailsGrid.Invalidate();
        }

        private void DetailsGrid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (_highlightedProductId == null || e.RowIndex < 0 || e.CellStyle == null)
                return;
            if (_detailsGrid.Rows[e.RowIndex].DataBoundItem is SaleDetailViewModel line &&
                line.ProductId == _highlightedProductId)
            {
                e.CellStyle.BackColor = BrandTheme.Blend(
                    BrandTheme.Accent, BrandTheme.Surface, 0.55);
                e.CellStyle.SelectionBackColor = e.CellStyle.BackColor;
            }
        }

        private void PulseTotal()
        {
            _totalPulseStep = 0;
            _totalPulseTimer ??= new System.Windows.Forms.Timer { Interval = 45 };
            _totalPulseTimer.Tick -= TotalPulseTimer_Tick;
            _totalPulseTimer.Tick += TotalPulseTimer_Tick;
            _totalPulseTimer.Stop();
            _totalPulseTimer.Start();
        }

        private void TotalPulseTimer_Tick(object? sender, EventArgs e)
        {
            if (IsDisposed || _totalLabel == null)
            {
                _totalPulseTimer?.Stop();
                return;
            }
            _totalPulseStep++;
            // Ease out: strong tint first, back to plain surface.
            var ratio = Math.Max(0d, 1d - _totalPulseStep / 8d);
            _totalLabel.BackColor = BrandTheme.Blend(
                BrandTheme.Surface, BrandTheme.Selection, ratio * 0.8);
            if (_totalPulseStep >= 8)
            {
                _totalPulseTimer?.Stop();
                _totalLabel.BackColor = BrandTheme.Surface;
            }
        }

        private void RemoveSelectedLine()
        {
            if (_detailsGrid.CurrentRow?.DataBoundItem is SaleDetailViewModel line)
            {
                _lineItems.Remove(line);
                UpdateTotal();
            }
        }

        private void DetailsView_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var fieldName = _detailsGrid.Columns[e.ColumnIndex].DataPropertyName;
            if (_detailsGrid.Rows[e.RowIndex].DataBoundItem is not SaleDetailViewModel line) return;

            if (fieldName == "Quantity")
            {
                // Spin-editor range was 1..9999; clamp, then clamp to stock.
                if (line.Quantity < 1) line.Quantity = 1;
                if (line.Quantity > 9999) line.Quantity = 9999;
                if (line.Quantity > line.AvailableStock)
                {
                    line.Quantity = Math.Max(1, line.AvailableStock);
                    ShowInfo($"Insufficient stock. Available: {line.AvailableStock}");
                }
                _detailsGrid.InvalidateRow(e.RowIndex);
                UpdateTotal();
            }
            else if (fieldName == "UnitPrice")
            {
                if (line.UnitPrice < 0) line.UnitPrice = 0;
                if (line.UnitPrice > 99999999) line.UnitPrice = 99999999;
                // LineTotal is computed from Quantity * UnitPrice; just refresh row + total.
                _detailsGrid.InvalidateRow(e.RowIndex);
                UpdateTotal();
            }
        }

        private decimal SubTotalAmount() => _lineItems.Sum(l => l.LineTotal);

        private decimal DiscountPercent() => _discountPercentEdit?.Value ?? 0m;

        private decimal DiscountAmount()
            => Math.Round(SubTotalAmount() * DiscountPercent() / 100m, 2, MidpointRounding.ToEven);

        private Customer? SelectedCustomer()
        {
            if (_customerLookup.EditValue == null) return null;
            var id = Convert.ToInt32(_customerLookup.EditValue);
            return _customers.FirstOrDefault(c => c.Id == id);
        }

        private int LoyaltyPointsToRedeem() => (int)(_loyaltyRedeemEdit?.Value ?? 0m);

        /// <summary>
        /// Estimated loyalty redemption value for display/total. The service
        /// re-validates authoritatively at save; an invalid request shows 0
        /// here and is rejected with the service's message on save.
        /// </summary>
        private decimal LoyaltyRedeemValueEstimate()
        {
            var points = LoyaltyPointsToRedeem();
            var customer = SelectedCustomer();
            if (points <= 0 || customer == null || _loyaltyService == null) return 0m;
            var bill = SubTotalAmount() - DiscountAmount();
            var redemption = _loyaltyService.Redeem(customer.LoyaltyPoints, points, bill);
            return redemption.IsValid ? redemption.ValueAmount : 0m;
        }

        private decimal NetDueAmount()
            => Math.Max(0m, SubTotalAmount() - DiscountAmount() - LoyaltyRedeemValueEstimate());

        private void RefreshLoyaltyLabel()
        {
            if (_loyaltyLabel == null) return;
            var customer = SelectedCustomer();
            _loyaltyLabel.Text = customer == null
                ? "Loyalty: -"
                : $"Loyalty: {customer.LoyaltyPoints:N0} pts";
            UpdateTotal();
        }

        private void RefreshSplitSummary()
        {
            if (_splitSummaryLabel == null) return;
            _splitSummaryLabel.Text = _splitTenders == null || _splitTenders.Count == 0
                ? string.Empty
                : string.Join(" + ", _splitTenders.Select(t => $"{t.Method} {t.Amount:N0}"));
        }

        private void OpenSplitTenderDialog()
        {
            if (!_lineItems.Any())
            {
                ShowInfo("Please add at least one product line first.");
                return;
            }
            var splitService = _splitPaymentService ?? new SplitPaymentService();
            using var dialog = new SplitTenderDialog(
                splitService,
                NetDueAmount(),
                allowCredit: _customerLookup.EditValue != null,
                existing: _splitTenders);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _splitTenders = dialog.Tenders;
                RefreshSplitSummary();
                UpdateChangeDue();
            }
        }

        private void UpdateTotal()
        {
            if (_totalLabel == null) return;
            var subTotal = SubTotalAmount();
            var netDue = NetDueAmount();
            _totalLabel.Text = netDue == subTotal
                ? $"Total: {netDue:C2}"
                : $"Total: {netDue:C2}  (subtotal {subTotal:C2})";
            UpdateChangeDue();
        }

        private void UpdateChangeDue()
        {
            if (_tenderedEdit == null || _changeDueLabel == null) return;
            var total = NetDueAmount();
            if (_splitTenders != null && _splitTenders.Count > 0)
            {
                var splitService = _splitPaymentService ?? new SplitPaymentService();
                var result = splitService.Evaluate(total, _splitTenders, allowCredit: true);
                _changeDueLabel.Text = result.ChangeAmount.ToString("C2");
                _changeDueLabel.Appearance.ForeColor =
                    result.RemainingAmount > 0 ? BrandTheme.Danger : BrandTheme.Primary;
                return;
            }
            var tendered = (decimal)_tenderedEdit.Value;
            var change = Math.Max(0m, tendered - total);
            _changeDueLabel.Text = change.ToString("C2");
            _changeDueLabel.Appearance.ForeColor =
                tendered > 0m && tendered < total ? BrandTheme.Danger : BrandTheme.Primary;
        }

        private async Task SaveSaleAsync()
        {
            // Validate
            if (_customerLookup.EditValue == null)
            {
                ShowInfo("Please select a customer.");
                return;
            }

            if (!_lineItems.Any())
            {
                ShowInfo("Please add at least one product line.");
                return;
            }

            // Check stock for all lines
            foreach (var line in _lineItems)
            {
                if (line.Quantity > line.AvailableStock)
                {
                    ShowError($"Insufficient stock for {line.ProductName}. Available: {line.AvailableStock}, Requested: {line.Quantity}");
                    return;
                }
            }

            // POS-standard manager approvals: discount over 10% and any
            // unit-price override below the product price. A signed-in
            // manager/admin holding the permission proceeds without a prompt.
            int? approvedByUserId = null;
            if (_serviceProvider != null && _posSecurityService != null)
            {
                if (_posSecurityService.RequiresManagerApproval("discount", DiscountPercent()))
                {
                    var (allowed, approver) = await PosUiGuard.EnsurePermissionAsync(
                        this, _serviceProvider, PosPermissions.DiscountOverride,
                        $"Discount {DiscountPercent():0.#}% on sale of {SubTotalAmount():N0} Ks");
                    if (!allowed)
                    {
                        ShowInfo("Sale cancelled — manager approval is required for discount over 10%.");
                        return;
                    }
                    approvedByUserId = approver?.Id;
                }
                var overridden = _lineItems.FirstOrDefault(l => l.UnitPrice < l.OriginalUnitPrice);
                if (overridden != null && _posSecurityService.RequiresManagerApproval("priceoverride"))
                {
                    var (allowed, approver) = await PosUiGuard.EnsurePermissionAsync(
                        this, _serviceProvider, PosPermissions.PriceOverride,
                        $"Price override: {overridden.ProductName} {overridden.OriginalUnitPrice:N0} -> {overridden.UnitPrice:N0} Ks");
                    if (!allowed)
                    {
                        ShowInfo("Sale cancelled — manager approval is required for price override.");
                        return;
                    }
                    approvedByUserId ??= approver?.Id;
                }
            }

            try
            {
                ShowProgress("Saving sale...");
                SetWaitCursor(true);
                _saveButton.Enabled = false;
                _holdButton.Enabled = false;
                _printButton.Enabled = false;
                _cancelButton.Enabled = false;

                var customerId = Convert.ToInt32(_customerLookup.EditValue);

                // Open cash shift for this cashier (cash tenders land in
                // its drawer totals). No open shift never blocks a sale.
                int? cashShiftId = null;
                if (_cashShiftRepo != null && _userSession?.CurrentUser != null)
                {
                    try
                    {
                        var openShift = await _cashShiftRepo.GetOpenShiftAsync(
                            _userSession.CurrentUser.Id, _userSession.CurrentUser.LocationId, CancellationToken);
                        cashShiftId = openShift?.Id;
                    }
                    catch
                    {
                        // Shift lookup is best-effort at checkout.
                    }
                }

                // Build sale
                var sale = new Sale
                {
                    CustomerId = customerId,
                    SaleDate = DateTime.UtcNow,
                    TotalAmount = NetDueAmount(),
                    DiscountAmount = DiscountAmount(),
                    TerminalId = PosUiGuard.TerminalId(_serviceProvider),
                    CashShiftId = cashShiftId,
                    // Stamp the cashier so the sales list can show/filter by
                    // cashier and cashiers see only their own sales.
                    CreatedBy = _userSession?.CurrentUser?.Id,
                    LocationId = _userSession?.CurrentUser?.LocationId
                };

                var details = _lineItems.Select(l => new SaleDetail
                {
                    ProductId = l.ProductId,
                    Quantity = l.Quantity,
                    UnitPrice = l.UnitPrice
                }).ToList();

                // Build payment instruction from the payment panel: split
                // tenders when chosen, otherwise the single tender as before.
                var tendered = (decimal)_tenderedEdit.Value;
                var payment = new SalePaymentRequest
                {
                    AmountTendered = tendered,
                    Method = _paymentMethodCombo.Text,
                    ReferenceNo = null,
                    Notes = null,
                    Tenders = _splitTenders is { Count: > 0 } ? _splitTenders : null,
                    LoyaltyPointsToRedeem = LoyaltyPointsToRedeem(),
                    ApprovedByUserId = approvedByUserId
                };

                // Create sale via service
                var createdSale = await _salesService.CreateSaleAsync(sale, details, payment, CancellationToken);
                _lastCompletedSaleId = createdSale.Id;

                // If we had a draft, delete it
                if (_currentDraft != null)
                {
                    await _saleTempService.DeleteAsync(_currentDraft.Id, CancellationToken);
                    _currentDraft = null;
                }

                ShowInfo($"Sale #{createdSale.Id} created successfully!\n" +
                         $"Paid: {createdSale.PaidAmount:C2} ({createdSale.PaymentMethod}) | Change: {createdSale.ChangeAmount:C2} | " +
                         $"Outstanding: {createdSale.NetAmount - createdSale.PaidAmount:C2}" +
                         (createdSale.LoyaltyPointsEarned > 0 || createdSale.LoyaltyPointsRedeemed > 0
                             ? $"\nLoyalty: earned {createdSale.LoyaltyPointsEarned} pts" +
                               (createdSale.LoyaltyPointsRedeemed > 0
                                   ? $", redeemed {createdSale.LoyaltyPointsRedeemed} pts" : string.Empty)
                             : string.Empty));
                _printButton.Enabled = true;
                this.DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to save sale: {ex.Message}");
            }
            finally
            {
                HideProgress();
                SetWaitCursor(false);
                _saveButton.Enabled = true;
                _holdButton.Enabled = true;
                _cancelButton.Enabled = true;
            }
        }

        private async Task HoldDraftAsync()
        {
            if (!_lineItems.Any())
            {
                ShowInfo("Please add at least one product line before holding.");
                return;
            }

            if (_customerLookup.EditValue == null)
            {
                ShowInfo("Please select a customer before holding.");
                return;
            }

            try
            {
                ShowProgress("Holding draft...");
                SetWaitCursor(true);
                _holdButton.Enabled = false;

                var draft = _currentDraft ?? new SaleTemp();
                draft.CustomerId = Convert.ToInt32(_customerLookup.EditValue);
                draft.CustomerName = _customerLookup.Text;
                draft.SaleDate = DateTime.UtcNow;

                // Convert UI view models to domain SaleDetail objects
                var saleDetails = _lineItems.Select(lv => new SaleDetail
                {
                    ProductId = lv.ProductId,
                    Quantity = lv.Quantity,
                    UnitPrice = lv.UnitPrice,
                    DiscountAmount = 0m,
                    TaxAmount = 0m,
                    Id = 0,
                    SaleId = 0
                }).ToList();

                // Aggregate duplicate lines and round calculations
                await _salesService.AggregateDuplicateLines(saleDetails);
                await _salesService.RoundLines(saleDetails);

                // Compute totals
                decimal totalDiscount = saleDetails.Sum(d => d.DiscountAmount);
                decimal totalTax = saleDetails.Sum(d => d.TaxAmount);
                decimal totalLineTotal = saleDetails.Sum(d => d.LineTotal);
                decimal netAmount = totalLineTotal - totalDiscount - totalTax;

                // Set totals in draft
                draft.TotalAmount = totalLineTotal;
                draft.DiscountAmount = totalDiscount;
                draft.TaxAmount = totalTax;
                draft.NetAmount = netAmount;
                draft.Status = "Draft";
                draft.Notes = "Auto-saved draft";

                if (_currentDraft != null)
                {
                    // Update existing draft
                    draft.Id = _currentDraft.Id;
                    await _saleTempService.UpdateAsync(draft, CancellationToken);
                    ShowInfo("Draft updated successfully.");
                }
                else
                {
                    // Create new draft
                    var createdDraft = await _saleTempService.AddAsync(draft, CancellationToken);
                    _currentDraft = createdDraft;
                    _isResumingDraft = true;
                    ShowInfo("Draft saved successfully.");
                }

                _printButton.Enabled = true;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to hold draft: {ex.Message}");
            }
            finally
            {
                HideProgress();
                SetWaitCursor(false);
                _holdButton.Enabled = true;
            }
        }

        /// <summary>
        /// Routes the completed sale to the configured thermal printer.
        /// Returns true when printed; false means "use the PDF fallback"
        /// (no printer configured, or sending failed and was reported).
        /// </summary>
        private async Task<bool> TryPrintThermalReceiptAsync(int saleId)
        {
            try
            {
                var sale = await _salesService.GetByIdAsync(saleId, CancellationToken);
                if (sale == null)
                    return false;
                var details = await _salesService.GetSaleDetailsAsync(saleId, CancellationToken);
                var companies = await _companyService.GetAllAsync(CancellationToken);
                var company = companies.FirstOrDefault(co => co.IsActive) ?? companies.FirstOrDefault();

                var items = new List<ReceiptLineItem>();
                foreach (var detail in details)
                {
                    var product = _allProducts.FirstOrDefault(pr => pr.Id == detail.ProductId)
                        ?? await _productService.GetByIdAsync(detail.ProductId, CancellationToken);
                    items.Add(new ReceiptLineItem(
                        product?.Name ?? $"Product #{detail.ProductId}",
                        detail.Quantity,
                        detail.UnitPrice,
                        detail.LineTotal));
                }

                var document = new ReceiptDocument
                {
                    ShopName = company?.Name ?? "MMNext POS",
                    ShopAddress = company?.Address,
                    ShopPhone = company?.Phone,
                    Title = "Receipt",
                    InvoiceNo = sale.InvoiceNo ?? sale.Id.ToString(),
                    IssuedAt = sale.SaleDate.ToLocalTime(),
                    CustomerName = sale.CustomerName ?? _customerLookup.Text,
                    Items = items,
                    SubTotal = sale.SubTotal,
                    DiscountAmount = sale.DiscountAmount,
                    TaxAmount = sale.TaxAmount,
                    TotalAmount = sale.TotalAmount,
                    PaidAmount = sale.PaidAmount,
                    ChangeAmount = sale.ChangeAmount,
                    PaymentMethod = sale.PaymentMethod
                };

                var isCash = string.Equals(
                    sale.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase);
                var result = await _printRouter!.PrintReceiptAsync(
                    document, "Receipt", openCashDrawer: isCash ? null : false,
                    CancellationToken).ConfigureAwait(true);

                if (result.Sent)
                {
                    ShowInfo($"Receipt printed to {result.PrinterName}.");
                    return true;
                }
                if (result.Status == PrintRouteStatus.Failed)
                    ShowError($"Thermal print failed: {result.Error}\nSaving PDF receipt instead.");
                return false;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                ShowError($"Thermal print failed: {ex.Message}\nSaving PDF receipt instead.");
                return false;
            }
        }

        private async Task PrintReceiptAsync()
        {
            int saleIdToPrint = 0;

            // Priority 1: Use the last completed sale ID if available
            if (_lastCompletedSaleId > 0)
            {
                saleIdToPrint = _lastCompletedSaleId;
            }
            // Priority 2: Use the current draft if exists
            else if (_currentDraft != null)
            {
                saleIdToPrint = _currentDraft.Id;
            }
            // Priority 3: If there are line items but no draft/saved sale, create a temporary draft for printing
            else if (_lineItems.Any())
            {
                if (_customerLookup.EditValue == null)
                {
                    ShowInfo("Please select a customer before printing.");
                    return;
                }

                var draft = new SaleTemp
                {
                    CustomerId = Convert.ToInt32(_customerLookup.EditValue),
                    CustomerName = _customerLookup.Text,
                    SaleDate = DateTime.UtcNow,
                    TotalAmount = _lineItems.Sum(l => l.LineTotal),
                    NetAmount = _lineItems.Sum(l => l.LineTotal),
                    Status = "Print"
                };
                _currentDraft = await _saleTempService.AddAsync(draft, CancellationToken);
                saleIdToPrint = _currentDraft.Id;
            }

            if (saleIdToPrint == 0)
            {
                ShowInfo("No sale to print.");
                return;
            }

            try
            {
                ShowProgress("Printing receipt...");
                SetWaitCursor(true);
                _printButton.Enabled = false;

                // Thermal routing first: when a Receipt printer is
                // configured, print ESC/POS (with cash-drawer kick for
                // cash sales) and skip the PDF. No printer configured
                // or a send failure falls back to the PDF receipt below.
                if (_printRouter != null && _lastCompletedSaleId > 0 &&
                    await TryPrintThermalReceiptAsync(saleIdToPrint).ConfigureAwait(true))
                {
                    return;
                }

                // Generate receipt PDF using report service with Myanmar Unicode support
                var report = new SaleReceiptReport(_salesService, _productService, _customerService, _translationService);
                await report.PopulateAsync(saleIdToPrint, CancellationToken);
                using var stream = new MemoryStream();
                report.ExportToPdf(stream);
                var receiptBytes = stream.ToArray();

                // Show SaveFileDialog to choose save location
                using var saveDialog = new SaveFileDialog
                {
                    Filter = "PDF Files (*.pdf)|*.pdf",
                    FileName = $"Receipt_Sale{saleIdToPrint}.pdf",
                    Title = "Save Receipt PDF"
                };

                if (saveDialog.ShowDialog(this) != DialogResult.OK)
                {
                    // User cancelled
                    return;
                }

                string pdfPath = saveDialog.FileName;
                try
                {
                    await File.WriteAllBytesAsync(pdfPath, receiptBytes, CancellationToken);
                }
                catch (Exception ex)
                {
                    ShowError($"Failed to save receipt: {ex.Message}");
                    return;
                }

                // Show success message
                var receiptText = GenerateReceiptText();
                var message = receiptText + Environment.NewLine + Environment.NewLine +
                              $"PDF saved to: {pdfPath}";
                MessageBox.Show(this, message, FormLocalizer.Translate("Receipt") + " - " + FormLocalizer.Translate("Sale") + " #" + saleIdToPrint, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                ShowError($"Failed to print receipt: {ex.Message}");
            }
            finally
            {
                HideProgress();
                SetWaitCursor(false);
                _printButton.Enabled = true;
            }
        }

        private string GenerateReceiptText()
        {
            var lines = new List<string>
            {
                "MMNext POS - Receipt",
                "====================",
                $"Sale #: {_currentDraft?.Id ?? 0}",
                $"Date: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                $"Customer: {_currentDraft?.CustomerName ?? "Walk-in"}",
                "----------------------------"
            };

            foreach (var line in _lineItems)
            {
                lines.Add($"{line.ProductName} x{line.Quantity} @ {line.UnitPrice:C2} = {line.LineTotal:C2}");
            }

            lines.Add("----------------------------");
            lines.Add($"Total: {_lineItems.Sum(l => l.LineTotal):C2}");
            lines.Add("====================");
            lines.Add("Thank you for your purchase!");

            return string.Join(Environment.NewLine, lines);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                this.DialogResult = DialogResult.Cancel;
                return true;
            }
            if (keyData == (Keys.Control | Keys.S))
            {
                _ = SaveSaleAsync();
                return true;
            }
            if (keyData == Keys.F2)
            {
                _ = HoldDraftAsync();
                return true;
            }
            if (keyData == Keys.F3)
            {
                _ = SearchAllProductsAsync();
                return true;
            }
            if (keyData == Keys.Enter && _productLookup.Focused)
            {
                _ = AddProductLineAsync();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private async Task SearchAllProductsAsync()
        {
            var keyword = _productLookup.Text?.Trim();
            try
            {
                SetWaitCursor(true);
                var results = await _productService.SearchAsync(keyword ?? string.Empty, 0, 50, _searchMethod, CancellationToken);
                if (!results.Any())
                {
                    ShowInfo("No products found.");
                    return;
                }

                if (results.Count == 1)
                {
                    AddProductToLine(results[0]);
                    _productLookup.EditValue = null;
                }
                else
                {
                    using var selector = new ProductSelectorForm(results);
                    if (selector.ShowDialog(this) == DialogResult.OK && selector.SelectedProduct != null)
                    {
                        AddProductToLine(selector.SelectedProduct);
                        _productLookup.EditValue = null;
                    }
                }
            }
            catch (Exception ex)
            {
                ShowError($"Search failed: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private void BindProductLookup()
        {
            _productLookup.Properties.DataSource = _allProducts;
            _productLookup.EditValue = null;
        }

        /// <summary>
        /// Owner-drawn product tile: name, price and a stock badge with
        /// a state-colored accent bar (in stock / low / out), hover and
        /// pressed feedback. Click behaviour is the plain Button one.
        /// </summary>
        private sealed class ProductTileButton : NativeButton
        {
            public enum State { InStock, LowStock, OutOfStock }

            private bool _hovered;
            private bool _pressed;

            public string TileName { get; set; } = string.Empty;
            public string PriceText { get; set; } = string.Empty;
            public string StockText { get; set; } = string.Empty;
            public State StockState { get; set; }

            public ProductTileButton()
            {
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                UseVisualStyleBackColor = false;
                BackColor = BrandTheme.Surface;
                ForeColor = BrandTheme.Text;
                Cursor = Cursors.Hand;
                MouseEnter += (s, e) => { _hovered = true; Invalidate(); };
                MouseLeave += (s, e) => { _hovered = false; _pressed = false; Invalidate(); };
                MouseDown += (s, e) => { _pressed = true; Invalidate(); };
                MouseUp += (s, e) => { _pressed = false; Invalidate(); };
                GotFocus += (s, e) => Invalidate();
                LostFocus += (s, e) => Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Parent?.BackColor ?? BrandTheme.Surface);

                var accent = StockState switch
                {
                    State.OutOfStock => BrandTheme.Danger,
                    State.LowStock => BrandTheme.Warning,
                    _ => BrandTheme.Accent
                };
                var fill = _pressed
                    ? BrandTheme.Selection
                    : _hovered
                        ? BrandTheme.Blend(BrandTheme.Surface, BrandTheme.Selection, 0.45)
                        : StockState == State.OutOfStock ? BrandTheme.CreamAlt : BrandTheme.Surface;

                var bounds = new Rectangle(1, 1, Width - 3, Height - 3);
                using (var path = BrandTheme.RoundedRect(bounds, BrandTheme.CornerRadius))
                {
                    using var fillBrush = new SolidBrush(fill);
                    g.FillPath(fillBrush, path);
                    using var borderPen = new Pen(
                        Focused || _hovered ? accent : BrandTheme.Border,
                        Focused || _hovered ? 2f : 1f);
                    g.DrawPath(borderPen, path);
                }
                using (var accentBrush = new SolidBrush(accent))
                {
                    g.FillRectangle(accentBrush, new Rectangle(1, 14, 5, Height - 28));
                }

                using var nameFont = new Font(BrandTheme.FontFamily, 10.5F, FontStyle.Bold);
                TextRenderer.DrawText(g, TileName, nameFont,
                    new Rectangle(14, 8, Width - 24, 42),
                    StockState == State.OutOfStock ? BrandTheme.MutedText : BrandTheme.Text,
                    TextFormatFlags.Left | TextFormatFlags.Top |
                    TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);

                using var priceFont = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold);
                TextRenderer.DrawText(g, PriceText, priceFont,
                    new Rectangle(14, Height - 36, Width - 110, 26),
                    BrandTheme.PrimaryText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis);

                // Stock badge, bottom-right pill.
                using var badgeFont = new Font(BrandTheme.FontFamily, 9F, FontStyle.Bold);
                var badgeWidth = Math.Min(104, TextRenderer.MeasureText(StockText, badgeFont).Width + 18);
                var badge = new Rectangle(Width - badgeWidth - 10, Height - 34, badgeWidth, 24);
                using (var badgePath = BrandTheme.RoundedRect(badge, 12))
                using (var badgeBrush = new SolidBrush(
                    BrandTheme.Blend(accent, BrandTheme.Surface, 0.72)))
                {
                    g.FillPath(badgeBrush, badgePath);
                }
                var badgeFore = StockState switch
                {
                    State.OutOfStock => BrandTheme.DangerText,
                    State.LowStock => BrandTheme.WarningText,
                    _ => BrandTheme.PrimaryText
                };
                TextRenderer.DrawText(g, StockText, badgeFont, badge, badgeFore,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis);
            }
        }

        #region ViewModel

        private class SaleDetailViewModel
        {
            public int ProductId { get; set; }
            public string ProductName { get; set; } = string.Empty;
            public string Sku { get; set; } = string.Empty;
            public int Quantity { get; set; }
            public decimal UnitPrice { get; set; }
            public decimal OriginalUnitPrice { get; set; }
            public int AvailableStock { get; set; }
            public decimal LineTotal => Quantity * UnitPrice;
        }

        #endregion
    }
}
