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
        private TableLayoutPanel _mainLayout = null!;
        private TableLayoutPanel _paymentLayout = null!;
        private TableLayoutPanel _optionsLayout = null!;
        private NativeButton _optionsToggleButton = null!;
        private NativeButton _clearSplitButton = null!;
        private NativeLabel _changeCaptionLabel = null!;
        private NativeLabel _totalDetailLabel = null!;
        private NativeLabel _shortcutHintLabel = null!;
        private bool _optionsExpanded;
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
            // Cashier flow starts at the scanner: focus search on open.
            this.Shown += (s, e) => FocusSearch();
            FormLocalizer.LanguageChanged += OnUiLanguageChanged;
            this.FormClosed += (s, e) => FormLocalizer.LanguageChanged -= OnUiLanguageChanged;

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

        // Sale screen layout (cashier-first): scan/tap to add, then PAY.
        // One header (big barcode/search + customer), cart + tiles, one
        // checkout card (tendered/method/quick cash left, Total/Change
        // huge right; discount/loyalty folded behind Options), one
        // action row with PAY dominant. No absolute positioning in the
        // checkout card, so nothing overlaps at the minimum window size.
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

            _mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(14, 12, 14, 6)
            };
            _mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));   // Header (search + customer)
            _mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // Cart + tiles
            _mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 182));  // Checkout card
            _mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));   // Actions (PAY dominant)
            _mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));   // Shortcut hint

            // ---- Header: barcode/search is the primary control, customer
            // is secondary on the right. Labels sit above the inputs so
            // the Myanmar captions stay readable at a glance.
            var headerPanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8)
            };
            var headerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 2,
                Padding = new Padding(14, 6, 14, 8),
                BackColor = BrandTheme.Surface
            };
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 156));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var productSearchLabel = HeaderCaption("Product:");
            var customerLabel = HeaderCaption("Customer:");

            _productLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 8, 2),
                Font = BrandTheme.InputFont,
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
            // Picking from the dropdown adds straight away (one step
            // less than pick-then-Enter); typing/scanning still uses
            // Enter, which keeps the barcode path unchanged.
            _productLookup.SelectionChangeCommitted += (s, e) =>
            {
                if (_productLookup.SelectedItem is Product picked)
                {
                    AddProductToLine(picked);
                    ClearProductLookup();
                    FocusSearch();
                }
            };

            _addLineButton = new NativeButton
            {
                Text = "Add Product",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 16, 2),
                Font = BrandTheme.BodyStrongFont
            };
            BrandTheme.StyleSecondaryButton(_addLineButton);
            _addLineButton.ToolTip = "Add a product line to the sale";
            _addLineButton.Click += async (s, e) => await AddProductLineAsync();

            _customerLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 0, 2),
                Font = BrandTheme.InputFont,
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
            _customerLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Phone", "Phone"));
            _customerLookup.ToolTip = "Select a customer for this sale";
            _customerLookup.EditValueChanged += (s, e) => RefreshLoyaltyLabel();
            // Customer chosen -> straight back to scanning.
            _customerLookup.SelectionChangeCommitted += (s, e) =>
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(new Action(FocusSearch));
            };

            BrandTheme.StyleInput(_customerLookup);
            BrandTheme.StyleInput(_productLookup);
            headerLayout.Controls.Add(productSearchLabel, 0, 0);
            headerLayout.SetColumnSpan(productSearchLabel, 2);
            headerLayout.Controls.Add(customerLabel, 2, 0);
            headerLayout.Controls.Add(_productLookup, 0, 1);
            headerLayout.Controls.Add(_addLineButton, 1, 1);
            headerLayout.Controls.Add(_customerLookup, 2, 1);
            headerPanel.Controls.Add(headerLayout);

            // ---- Cart (left) + product tiles (right). SKU column dropped:
            // name/qty/price/line total/stock is all a cashier reads.
            _detailsGrid = NativeGridHelper.CreateEditableGrid();
            _detailsGrid.RowTemplate.Height = 38;
            _detailsGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("ProductName", "Product", 300),
                NativeGridHelper.MakeEditable(NativeGridHelper.TextColumn("Quantity", "Qty", 76)),
                NativeGridHelper.MakeEditable(NativeGridHelper.TextColumn("UnitPrice", "Unit Price", 116, "c2")),
                NativeGridHelper.TextColumn("LineTotal", "Line Total", 136, "c2"),
                NativeGridHelper.TextColumn("AvailableStock", "Stock", 68)
            });
            _detailsGrid.CellValueChanged += DetailsView_CellValueChanged;
            _detailsGrid.CellFormatting += DetailsGrid_CellFormatting;
            _detailsGrid.DataSource = _lineItems;

            var tilePanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(8, 0, 0, 0)
            };
            var tileLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(10, 8, 10, 4),
                BackColor = BrandTheme.Surface
            };
            tileLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));  // Category tabs
            tileLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // Tiles
            tileLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));  // Count / no-match hint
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
                Font = BrandTheme.CaptionFont,
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleLeft
            };
            tileLayout.Controls.Add(_categoryTabsPanel, 0, 0);
            tileLayout.Controls.Add(_productTilesPanel, 0, 1);
            tileLayout.Controls.Add(_tileCountLabel, 0, 2);
            tilePanel.Controls.Add(tileLayout);

            var cartTilesSplit = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 8)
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

            // ---- Checkout card: payment controls left, Total/Change
            // right and by far the biggest text on the screen.
            var checkoutPanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0)
            };
            var checkoutLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(14, 10, 14, 10),
                BackColor = BrandTheme.Surface
            };
            checkoutLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
            checkoutLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));

            var paymentLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Margin = new Padding(0, 0, 18, 0),
                BackColor = BrandTheme.Surface
            };
            paymentLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));  // Tendered + method
            paymentLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));  // Quick cash
            paymentLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));  // Options toggle + split
            paymentLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));   // Discount/loyalty (folded)

            // Tendered + method
            var tenderedLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 6),
                BackColor = BrandTheme.Surface
            };
            tenderedLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
            tenderedLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            tenderedLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
            tenderedLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            var tenderedLabel = FieldCaption("Tendered:");
            _tenderedEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 12, 2),
                Font = BrandTheme.HeadingLargeFont,
                Properties = { MinValue = 0, MaxValue = 99999999, Increment = 0.01m }
            };
            var methodLabel = FieldCaption("Method:");
            _paymentMethodCombo = new NativeComboBoxEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 0, 2),
                Font = BrandTheme.TouchButtonFont,
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            _paymentMethodCombo.Properties.Items.AddRange(new[] { "Cash", "Card", "Bank Transfer", "QR", "Credit" });
            _paymentMethodCombo.SelectedIndex = 0;
            _tenderedEdit.EditValueChanged += (s, e) => UpdateChangeDue();
            _paymentMethodCombo.SelectedIndexChanged += (s, e) => UpdateChangeDue();
            _paymentMethodCombo.SelectionChangeCommitted += (s, e) => FocusSearch();
            BrandTheme.StyleInput(_tenderedEdit);
            BrandTheme.StyleInput(_paymentMethodCombo);
            tenderedLayout.Controls.Add(tenderedLabel, 0, 0);
            tenderedLayout.Controls.Add(_tenderedEdit, 1, 0);
            tenderedLayout.Controls.Add(methodLabel, 2, 0);
            tenderedLayout.Controls.Add(_paymentMethodCombo, 3, 0);
            paymentLayout.Controls.Add(tenderedLayout, 0, 0);

            // Quick cash: Exact first (the common case), then notes.
            // One tap sets tendered and focus returns to search.
            var quickCashLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 7,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 6),
                BackColor = BrandTheme.Surface
            };
            for (var qc = 0; qc < 7; qc++)
                quickCashLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 7f));
            var exactButton = new NativeButton
            {
                Text = "Exact",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 6, 2),
                Font = BrandTheme.TouchButtonFont,
                ToolTip = "Tender the exact total"
            };
            BrandTheme.StylePrimaryButton(exactButton);
            exactButton.Click += (s, e) =>
            {
                _tenderedEdit.Value = Math.Min(NetDueAmount(), _tenderedEdit.Properties.MaxValue);
                UpdateChangeDue();
                FocusSearch();
            };
            quickCashLayout.Controls.Add(exactButton, 0, 0);
            var quickAmounts = new[] { 1000m, 5000m, 10000m, 20000m, 50000m, 100000m };
            for (var qi = 0; qi < quickAmounts.Length; qi++)
            {
                var amount = quickAmounts[qi];
                var quickButton = new NativeButton
                {
                    Text = amount.ToString("N0"),
                    Dock = DockStyle.Fill,
                    Margin = new Padding(0, 2, qi == quickAmounts.Length - 1 ? 0 : 6, 2),
                    Font = BrandTheme.TouchButtonFont,
                    ToolTip = "Set tendered amount"
                };
                BrandTheme.StyleSecondaryButton(quickButton);
                quickButton.Click += (s, e) =>
                {
                    _tenderedEdit.Value = amount;
                    UpdateChangeDue();
                    FocusSearch();
                };
                quickCashLayout.Controls.Add(quickButton, qi + 1, 0);
            }
            paymentLayout.Controls.Add(quickCashLayout, 0, 1);

            // Options toggle (discount/loyalty) + split payment, which
            // stays visible: KBZPay + cash is an everyday case.
            var splitLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0),
                BackColor = BrandTheme.Surface
            };
            splitLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 168));
            splitLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 196));
            splitLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            splitLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52));

            _optionsToggleButton = new NativeButton
            {
                Text = "▸ Options:",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 8, 2),
                Font = BrandTheme.BodyStrongFont
            };
            BrandTheme.StyleGhostButton(_optionsToggleButton);
            _optionsToggleButton.Click += (s, e) => SetOptionsExpanded(!_optionsExpanded, focusDiscount: !_optionsExpanded);
            splitLayout.Controls.Add(_optionsToggleButton, 0, 0);

            _splitTenderButton = new NativeButton
            {
                Text = "Split Payment",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 8, 2),
                Font = BrandTheme.BodyStrongFont,
                ToolTip = "Pay with several methods (e.g. KBZPay + Cash)"
            };
            BrandTheme.StyleSecondaryButton(_splitTenderButton);
            _splitTenderButton.Click += (s, e) => OpenSplitTenderDialog();
            splitLayout.Controls.Add(_splitTenderButton, 1, 0);

            _splitSummaryLabel = new NativeLabel
            {
                Text = string.Empty,
                Font = BrandTheme.CaptionStrongFont,
                ForeColor = BrandTheme.PrimaryText,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                Margin = new Padding(4, 0, 4, 0),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleLeft
            };
            splitLayout.Controls.Add(_splitSummaryLabel, 2, 0);

            _clearSplitButton = new NativeButton
            {
                Text = "✕",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 0, 2),
                Visible = false,
                ToolTip = "Clear split payment (back to single tender)"
            };
            BrandTheme.StyleGhostButton(_clearSplitButton);
            _clearSplitButton.Click += (s, e) =>
            {
                _splitTenders = null;
                RefreshSplitSummary();
                UpdateChangeDue();
                FocusSearch();
            };
            splitLayout.Controls.Add(_clearSplitButton, 3, 0);
            paymentLayout.Controls.Add(splitLayout, 0, 2);

            // Folded row: bill discount % + loyalty redeem. Hidden
            // until Options is tapped (or a loyalty customer is picked).
            _optionsLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 5,
                RowCount = 1,
                Margin = new Padding(0, 6, 0, 0),
                BackColor = BrandTheme.Surface,
                Visible = false
            };
            _optionsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
            _optionsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
            _optionsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _optionsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            _optionsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));

            var discountLabel = FieldCaption("Discount %:");
            _discountPercentEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 12, 6),
                Font = BrandTheme.TouchButtonFont,
                Properties = { MinValue = 0, MaxValue = 100, Increment = 1, IsFloatValue = true },
                ToolTip = "Bill discount percent. Over 10% needs manager approval."
            };
            _discountPercentEdit.EditValueChanged += (s, e) => UpdateTotal();
            BrandTheme.StyleInput(_discountPercentEdit);

            _loyaltyLabel = new NativeLabel
            {
                Text = "Loyalty: -",
                Font = BrandTheme.BodyStrongFont,
                ForeColor = BrandTheme.PrimaryText,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var redeemLabel = FieldCaption("Redeem pts:");
            _loyaltyRedeemEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 0, 6),
                Font = BrandTheme.TouchButtonFont,
                Properties = { MinValue = 0, MaxValue = 1000000, Increment = 100 },
                ToolTip = "Loyalty points to redeem (min 100, max 20% of bill)"
            };
            _loyaltyRedeemEdit.EditValueChanged += (s, e) => UpdateTotal();
            BrandTheme.StyleInput(_loyaltyRedeemEdit);

            _optionsLayout.Controls.Add(discountLabel, 0, 0);
            _optionsLayout.Controls.Add(_discountPercentEdit, 1, 0);
            _optionsLayout.Controls.Add(_loyaltyLabel, 2, 0);
            _optionsLayout.Controls.Add(redeemLabel, 3, 0);
            _optionsLayout.Controls.Add(_loyaltyRedeemEdit, 4, 0);
            paymentLayout.Controls.Add(_optionsLayout, 0, 3);
            _paymentLayout = paymentLayout;

            // Totals: caption + amount pairs; amounts are numeric only
            // so the captions localize cleanly and stay huge.
            var totalsLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 5,
                Margin = new Padding(0),
                BackColor = BrandTheme.Surface
            };
            totalsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8));
            totalsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            totalsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));  // Total caption
            totalsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));  // Total amount
            totalsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));  // Items / subtotal detail
            totalsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));  // Change caption
            totalsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // Change amount
            var totalsAccent = new Panel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 10, 2),
                BackColor = BrandTheme.Accent
            };
            totalsLayout.Controls.Add(totalsAccent, 0, 0);
            totalsLayout.SetRowSpan(totalsAccent, 5);

            var totalCaption = new NativeLabel
            {
                Text = "Total",
                Font = BrandTheme.TouchButtonFont,
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.BottomRight
            };
            _totalLabel = new NativeLabel
            {
                Text = "0.00",
                Appearance = { Font = new Font(BrandTheme.FontFamily, 34F, FontStyle.Bold), ForeColor = BrandTheme.PrimaryText },
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleRight
            };
            _totalDetailLabel = new NativeLabel
            {
                Text = string.Empty,
                Font = BrandTheme.CaptionFont,
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.TopRight
            };
            _changeCaptionLabel = new NativeLabel
            {
                Text = "Change due",
                Font = BrandTheme.TouchButtonFont,
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.BottomRight
            };
            _changeDueLabel = new NativeLabel
            {
                Text = "0.00",
                Appearance = { Font = new Font(BrandTheme.FontFamily, 26F, FontStyle.Bold), ForeColor = BrandTheme.Primary },
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleRight
            };
            totalsLayout.Controls.Add(totalCaption, 1, 0);
            totalsLayout.Controls.Add(_totalLabel, 1, 1);
            totalsLayout.Controls.Add(_totalDetailLabel, 1, 2);
            totalsLayout.Controls.Add(_changeCaptionLabel, 1, 3);
            totalsLayout.Controls.Add(_changeDueLabel, 1, 4);

            checkoutLayout.Controls.Add(paymentLayout, 0, 0);
            checkoutLayout.Controls.Add(totalsLayout, 1, 0);
            checkoutPanel.Controls.Add(checkoutLayout);

            // ---- Action row: secondary actions left at equal small
            // weight, PAY alone on the right, biggest button here.
            var actionLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 6,
                RowCount = 1,
                Margin = new Padding(0, 8, 0, 0)
            };
            // Fixed widths sum under the 1024 minimum window width,
            // so PAY is never clipped; the spacer absorbs the rest.
            actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
            actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
            actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));

            _removeLineButton = new NativeButton
            {
                Text = "Remove Line",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 8, 4),
                Font = BrandTheme.BodyStrongFont,
                ToolTip = "Remove the selected product line"
            };
            BrandTheme.StyleDangerOutlineButton(_removeLineButton);
            _removeLineButton.Click += (s, e) => RemoveSelectedLine();
            actionLayout.Controls.Add(_removeLineButton, 0, 0);

            _holdButton = new NativeButton
            {
                Text = "⏸ Hold Draft",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 8, 4),
                Font = BrandTheme.TouchButtonFont,
                ToolTip = "Hold the current draft for later resumption"
            };
            BrandTheme.StyleWarningButton(_holdButton);
            _holdButton.Click += async (s, e) => await HoldDraftAsync();
            actionLayout.Controls.Add(_holdButton, 1, 0);

            _printButton = new NativeButton
            {
                Text = "🖨 Print Receipt",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 8, 4),
                Font = BrandTheme.TouchButtonFont,
                Enabled = false,
                ToolTip = "Print a receipt for the current sale"
            };
            BrandTheme.StyleSecondaryButton(_printButton);
            _printButton.Click += async (s, e) => await PrintReceiptAsync();
            actionLayout.Controls.Add(_printButton, 2, 0);

            _cancelButton = new NativeButton
            {
                Text = "✕ Cancel / Void",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 8, 4),
                Font = BrandTheme.TouchButtonFont,
                ToolTip = "Cancel the current sale and close the form"
            };
            // Outline, not filled: closing the sale should never be
            // the easiest tap on the screen.
            BrandTheme.StyleDangerOutlineButton(_cancelButton);
            _cancelButton.Click += (s, e) => this.DialogResult = DialogResult.Cancel;
            actionLayout.Controls.Add(_cancelButton, 3, 0);

            _saveButton = new NativeButton
            {
                Text = "💰 PAY",
                Dock = DockStyle.Fill,
                Margin = new Padding(8, 0, 0, 0),
                ToolTip = "Save the current sale"
            };
            BrandTheme.StylePayButton(_saveButton);
            _saveButton.Font = new Font(BrandTheme.FontFamily, 19F, FontStyle.Bold);
            _saveButton.Click += async (s, e) => await SaveSaleAsync();
            actionLayout.Controls.Add(_saveButton, 5, 0);

            _shortcutHintLabel = new NativeLabel
            {
                Text = string.Empty,
                Font = BrandTheme.CaptionFont,
                ForeColor = BrandTheme.MutedText,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleLeft
            };
            RefreshShortcutHint();

            _mainLayout.Controls.Add(headerPanel, 0, 0);
            _mainLayout.Controls.Add(cartTilesSplit, 0, 1);
            _mainLayout.Controls.Add(checkoutPanel, 0, 2);
            _mainLayout.Controls.Add(actionLayout, 0, 3);
            _mainLayout.Controls.Add(_shortcutHintLabel, 0, 4);
            this.Controls.Add(_mainLayout);
        }

        private static NativeLabel HeaderCaption(string text) => new NativeLabel
        {
            Text = text,
            Font = BrandTheme.CaptionStrongFont,
            ForeColor = BrandTheme.MutedText,
            BackColor = BrandTheme.Surface,
            Dock = DockStyle.Fill,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            TextAlign = ContentAlignment.BottomLeft
        };

        private static NativeLabel FieldCaption(string text) => new NativeLabel
        {
            Text = text,
            Font = BrandTheme.BodyStrongFont,
            ForeColor = BrandTheme.Text,
            BackColor = BrandTheme.Surface,
            Dock = DockStyle.Fill,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            TextAlign = ContentAlignment.MiddleLeft
        };

        /// <summary>
        /// Focus always returns to barcode/search after an action, so
        /// the next scan lands without the cashier touching the mouse.
        /// Existing search text is selected so a scan overwrites it.
        /// </summary>
        private void FocusSearch()
        {
            if (IsDisposed || _productLookup == null || !_productLookup.CanFocus)
                return;
            _productLookup.Focus();
            if (_productLookup.Text.Length > 0)
                _productLookup.Select(0, _productLookup.Text.Length);
        }

        /// <summary>
        /// Folds/unfolds the discount + loyalty row, growing the
        /// checkout card (and shrinking the cart) only while open.
        /// </summary>
        private void SetOptionsExpanded(bool expanded, bool focusDiscount = false)
        {
            _optionsExpanded = expanded;
            if (_optionsLayout != null)
                _optionsLayout.Visible = expanded;
            if (_paymentLayout != null && _paymentLayout.RowStyles.Count > 3)
                _paymentLayout.RowStyles[3].Height = expanded ? 56 : 0;
            if (_mainLayout != null && _mainLayout.RowStyles.Count > 2)
                _mainLayout.RowStyles[2].Height = expanded ? 238 : 182;
            RefreshOptionsToggleText();
            if (expanded && focusDiscount && _discountPercentEdit != null && _discountPercentEdit.CanFocus)
            {
                _discountPercentEdit.Focus();
                _discountPercentEdit.Select(0, _discountPercentEdit.Text.Length);
            }
            else if (!expanded)
            {
                FocusSearch();
            }
        }

        private void RefreshOptionsToggleText()
        {
            if (_optionsToggleButton == null) return;
            // A dot marks a folded-away discount/redeem that is still
            // active, so it is never hidden without a trace.
            var active = DiscountPercent() > 0 || LoyaltyPointsToRedeem() > 0;
            _optionsToggleButton.Text =
                $"{(_optionsExpanded ? "▾" : "▸")} {_translationService.GetText("Options:")}" +
                (!_optionsExpanded && active ? " •" : string.Empty);
        }

        private void RefreshShortcutHint()
        {
            if (_shortcutHintLabel == null) return;
            _shortcutHintLabel.Text =
                $"F3 {_translationService.GetText("Search")}   ·   " +
                $"F2 {_translationService.GetText("Hold Draft")}   ·   " +
                $"Ctrl+S {_translationService.GetText("PAY")}   ·   " +
                $"Esc {_translationService.GetText("Cancel")}";
        }

        /// <summary>
        /// Dynamic captions (total detail, change/short, loyalty,
        /// split summary, hint, tiles) are composed with GetText, so
        /// refresh them when the UI language flips while open.
        /// </summary>
        private void OnUiLanguageChanged()
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(OnUiLanguageChanged));
                return;
            }
            RefreshShortcutHint();
            RefreshOptionsToggleText();
            RefreshLoyaltyLabel();
            RefreshSplitSummary();
            BuildCategoryTabs();
            RefreshProductTiles();
            UpdateTotal();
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

                _totalLabel.Text = _currentDraft.NetAmount.ToString("C2");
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
                Font = BrandTheme.CaptionStrongFont,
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
                FocusSearch();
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
                FocusSearch();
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
                FocusSearch();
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
                {
                    FocusSearch();
                    return;
                }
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
                FocusSearch();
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
            FocusSearch();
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
            FocusSearch();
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
                ? _translationService.GetText("Loyalty: -")
                : $"{_translationService.GetText("Loyalty")}: {customer.LoyaltyPoints:N0} pts";
            // A customer with points to spend gets the redeem row
            // unfolded; everyone else keeps the folded, simple screen.
            if (customer != null && customer.LoyaltyPoints > 0 && !_optionsExpanded)
                SetOptionsExpanded(true);
            UpdateTotal();
        }

        private void RefreshSplitSummary()
        {
            if (_splitSummaryLabel == null) return;
            var hasSplit = _splitTenders != null && _splitTenders.Count > 0;
            _splitSummaryLabel.Text = hasSplit
                ? string.Join(" + ", _splitTenders!.Select(
                    t => $"{_translationService.GetText(t.Method)} {t.Amount:N0}"))
                : string.Empty;
            if (_clearSplitButton != null)
                _clearSplitButton.Visible = hasSplit;
        }

        private void OpenSplitTenderDialog()
        {
            if (!_lineItems.Any())
            {
                ShowInfo("Please add at least one product line first.");
                FocusSearch();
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
            FocusSearch();
        }

        private void UpdateTotal()
        {
            if (_totalLabel == null) return;
            var subTotal = SubTotalAmount();
            var netDue = NetDueAmount();
            _totalLabel.Text = netDue.ToString("C2");
            if (_totalDetailLabel != null)
            {
                var items = _lineItems.Sum(l => l.Quantity);
                _totalDetailLabel.Text = netDue == subTotal
                    ? $"{_translationService.GetText("Items")}: {items:N0}"
                    : $"{_translationService.GetText("Items")}: {items:N0}   ·   " +
                      $"{_translationService.GetText("Subtotal")}: {subTotal:C2}";
            }
            RefreshOptionsToggleText();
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
                var splitShort = result.RemainingAmount > 0;
                _changeCaptionLabel.Text = _translationService.GetText(
                    splitShort ? "Short" : "Change due");
                _changeDueLabel.Text = (splitShort
                    ? result.RemainingAmount
                    : result.ChangeAmount).ToString("C2");
                _changeDueLabel.Appearance.ForeColor =
                    splitShort ? BrandTheme.Danger : BrandTheme.Primary;
                return;
            }
            var tendered = (decimal)_tenderedEdit.Value;
            // Display only (the saved change is computed by the
            // service): while tendered is short, show how much more
            // is needed instead of a red 0.00.
            var shortfall = tendered > 0m && tendered < total ? total - tendered : 0m;
            _changeCaptionLabel.Text = _translationService.GetText(
                shortfall > 0m ? "Short" : "Change due");
            _changeDueLabel.Text = (shortfall > 0m
                ? shortfall
                : Math.Max(0m, tendered - total)).ToString("C2");
            _changeDueLabel.Appearance.ForeColor =
                shortfall > 0m ? BrandTheme.Danger : BrandTheme.Primary;
        }

        private async Task SaveSaleAsync()
        {
            // Validate
            if (_customerLookup.EditValue == null)
            {
                ShowInfo("Please select a customer.");
                _customerLookup.Focus();
                return;
            }

            if (!_lineItems.Any())
            {
                ShowInfo("Please add at least one product line.");
                FocusSearch();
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
                if (this.DialogResult != DialogResult.OK)
                    FocusSearch();
            }
        }

        private async Task HoldDraftAsync()
        {
            if (!_lineItems.Any())
            {
                ShowInfo("Please add at least one product line before holding.");
                FocusSearch();
                return;
            }

            if (_customerLookup.EditValue == null)
            {
                ShowInfo("Please select a customer before holding.");
                _customerLookup.Focus();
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
                FocusSearch();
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
                    _customerLookup.Focus();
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
                FocusSearch();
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
                FocusSearch();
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

                using var nameFont = BrandTheme.SmallStrongFont;
                TextRenderer.DrawText(g, TileName, nameFont,
                    new Rectangle(14, 8, Width - 24, 42),
                    StockState == State.OutOfStock ? BrandTheme.MutedText : BrandTheme.Text,
                    TextFormatFlags.Left | TextFormatFlags.Top |
                    TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);

                using var priceFont = BrandTheme.TouchButtonFont;
                TextRenderer.DrawText(g, PriceText, priceFont,
                    new Rectangle(14, Height - 36, Width - 110, 26),
                    BrandTheme.PrimaryText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis);

                // Stock badge, bottom-right pill.
                using var badgeFont = BrandTheme.CaptionStrongFont;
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
