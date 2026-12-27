using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Main application shell (native WinForms).
    /// Provides a navigation sidebar and content area using ListPage base classes.
    /// </summary>
    public partial class MainForm : AsyncFormBase
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly IUserSession _userSession;
        private readonly IMainNavigationService _navigationService;
        private readonly ISalesService _salesService;
        private readonly IProductService _productService;
        private readonly ICustomerService _customerService;
        private readonly ISupplierService _supplierService;
        private readonly IOutstandingService _outstandingService;
        private readonly ISaleTempService _saleTempService;
        private readonly ISalesReturnService _salesReturnService;
        private readonly IPurchaseService _purchaseService;
        private readonly IInventoryService _inventoryService;
        private readonly IStockTransferRepository _stockTransferRepository;
        private readonly IStockTransferService _stockTransferService;
        private readonly IExpenseService _expenseService;
        private readonly IExpenseTypeService _expenseTypeService;
        private readonly IPaymentService _paymentService = null!;
        private readonly IPaymentRepository _paymentRepository;
        private readonly IPurchaseReturnRepository _purchaseReturnRepository;

        // Master data services
        private readonly ICategoryService _categoryService;
        private readonly IUnitService _unitService;
        private readonly IGroupService _groupService;
        private readonly ICurrencyService _currencyService;
        private readonly ITaxService _taxService;
        private readonly IDiscountService _discountService;
        private readonly ILocationService _locationService;
        private readonly ICompanyService _companyService;
        private readonly IUserService _userService;
        private readonly IRoleService _roleService;
        private readonly IUserRoleService _userRoleService;
        private readonly IMenuRoleService _menuRoleService;
        private readonly IReportMenusService _reportMenusService;
        private readonly IEmailSettingService _emailSettingService;
        private readonly IThemeService _themeService;
        private readonly ILanguageService _languageService;
        private readonly ITranslationService _translationService;
        private readonly IReportService _reportService;

        // UI language toggle (EN / မြန်မာ)
        private NativeButton _languageButton = null!;

        // Concrete list page instances
        private ProductsListPage _productsListPage = null!;
        private CustomersListPage _customersListPage = null!;
        private SalesListPage _salesListPage = null!;
        private OutstandingListPage _outstandingListPage = null!;

        // Master data ListPages
        private CategoriesListPage _categoriesListPage = null!;
        private UnitsListPage _unitsListPage = null!;
        private TaxesListPage _taxesListPage = null!;
        private LocationsListPage _locationsListPage = null!;
        private CompaniesListPage _companiesListPage = null!;
        private UsersListPage _usersListPage = null!;
        private RolesListPage _rolesListPage = null!;
        private ReportMenusListPage _reportMenusListPage = null!;
        private SuppliersListPage _suppliersListPage = null!;

        // System administration screens
        private BackupsListPage _backupsListPage = null!;
        private SuperAdminForm _superAdminForm = null!;
        private ConnectionTestPage _connectionTestPage = null!;

        // Transaction ListPages
        private SaleTempsListPage _saleTempsListPage = null!;
        private SalesReturnsListPage _salesReturnsListPage = null!;
        private PurchasesListPage _purchasesListPage = null!;
        private PurchaseReturnsListPage _purchaseReturnsListPage = null!;
        private StockMovementsListPage _stockMovementsListPage = null!;
        private AssembliesListPage _assembliesListPage = null!;
        private StockTransfersListPage _stockTransfersListPage = null!;
        private ExpensesListPage _expensesListPage = null!;
        private ExpenseTypesListPage _expenseTypesListPage = null!;
        private JournalVouchersListPage _journalVouchersListPage = null!;
        private PaymentsListPage _paymentsListPage = null!;

        // Dashboards
        private QuickSummaryDashboardPage _quickSummaryDashboardPage = null!;
        private DataViewDashboardPage _dataViewDashboardPage = null!;
        private FinancialViewDashboardPage _financialViewDashboardPage = null!;
        private DashboardWidgetsListPage _dashboardWidgetsListPage = null!;

        // Printers
        private PrinterSettingsListPage _printerSettingsListPage = null!;

        // Inventory & menu registers
        private SerialNumbersListPage _serialNumbersListPage = null!;
        private SalePriceHistoryListPage _salePriceHistoryListPage = null!;

        // Starman multi-site
        private RemoteWarehousesListPage _remoteWarehousesListPage = null!;
        private StarStockTransfersReceivedListPage _starStockTransfersReceivedListPage = null!;
        private StarSalePriceTransfersListPage _starSalePriceTransfersListPage = null!;

        private ReportsViewerForm _reportsViewerForm = null!;
        private CashShiftPage _cashShiftPage = null!;
        private StocktakePage _stocktakePage = null!;
        private PaymentBreakdownPage _paymentBreakdownPage = null!;
        private AssistantChatPage _assistantChatPage = null!;
        private ThemePickerPage _themePickerPage = null!;
        private Panel _accountPage = null!;
        private DeviceSettingsPage _deviceSettingsPage = null!;
        private readonly IBurmeseAssistantService _burmeseAssistantService;

        // Navigation (native: sidebar list + content panel, was
        // DevExpress FluentDesignFormContainer/NavigationPane)
        private Panel _mainContainer = null!;
        private ListBox _navigationList = null!;
        private readonly List<(string Caption, Control Content)> _navigationPages = new();
        private NativePanel _sidebarPanel = null!;
        private NativeButton _userInfoButton = null!;
        private int _navHoverIndex = -1;

        // Grouped sidebar menu: collapsible group headers with page items
        // underneath. _navEntries is the flattened, currently visible rows
        // (header rows have PageIndex -1); _navigationPages stays the page
        // registry ShowNavigationPage indexes into.
        private sealed class NavGroup
        {
            public NavGroup(string title) => Title = title;
            public string Title { get; }
            public bool Expanded { get; set; } = true;
            public List<int> PageIndexes { get; } = new();
        }

        private sealed class NavEntry
        {
            public NavEntry(NavGroup group) => Group = group;
            public NavEntry(NavGroup group, int pageIndex, string caption)
            {
                Group = group;
                PageIndex = pageIndex;
                Caption = caption;
            }
            public NavGroup Group { get; }
            public int PageIndex { get; } = -1;
            public string Caption { get; } = string.Empty;
            public bool IsHeader => PageIndex < 0;
            public override string ToString() => IsHeader ? Group.Title : Caption;
        }

        private readonly List<NavGroup> _navGroups = new();
        private readonly List<NavEntry> _navEntries = new();
        private NavGroup? _currentNavGroup;
        private int _selectedPageIndex = -1;
        private bool _rebuildingNav;

        public MainForm(
                    IServiceProvider serviceProvider,
                    IUserSession userSession,
                    IMainNavigationService navigationService,
                    ISalesService salesService,
                    IProductService productService,
                    ICustomerService customerService,
                    ISupplierService supplierService,
                    IOutstandingService outstandingService,
                    ISaleTempService saleTempService,
                    ISalesReturnService salesReturnService,
                    IPurchaseService purchaseService,
                    IInventoryService inventoryService,
                    IStockTransferRepository stockTransferRepository,
                    IStockTransferService stockTransferService,
                    IExpenseService expenseService,
                    IExpenseTypeService expenseTypeService,
                    IPaymentService paymentService,
                    IPaymentRepository paymentRepository,
                    IPurchaseReturnRepository purchaseReturnRepository,
                    ICategoryService categoryService,
                    IUnitService unitService,
                    IGroupService groupService,
                    ICurrencyService currencyService,
                    ITaxService taxService,
                    IDiscountService discountService,
                    ILocationService locationService,
                    ICompanyService companyService,
                    IUserService userService,
                    IRoleService roleService,
                    IUserRoleService userRoleService,
                    IMenuRoleService menuRoleService,
                    IReportMenusService reportMenusService,
                    IEmailSettingService emailSettingService,
                    IThemeService themeService,
                    ILanguageService languageService,
                    ITranslationService translationService,
                    IReportService reportService,
                    IBurmeseAssistantService burmeseAssistantService)
        {
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
            _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
            _saleTempService = saleTempService ?? throw new ArgumentNullException(nameof(saleTempService));
            _salesReturnService = salesReturnService ?? throw new ArgumentNullException(nameof(salesReturnService));
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _stockTransferRepository = stockTransferRepository ?? throw new ArgumentNullException(nameof(stockTransferRepository));
            _stockTransferService = stockTransferService ?? throw new ArgumentNullException(nameof(stockTransferService));
            _expenseService = expenseService ?? throw new ArgumentNullException(nameof(expenseService));
            _expenseTypeService = expenseTypeService ?? throw new ArgumentNullException(nameof(expenseTypeService));
            _paymentService = paymentService ?? throw new ArgumentNullException(nameof(paymentService));
            _paymentRepository = paymentRepository ?? throw new ArgumentNullException(nameof(paymentRepository));
            _purchaseReturnRepository = purchaseReturnRepository ?? throw new ArgumentNullException(nameof(purchaseReturnRepository));

            _categoryService = categoryService ?? throw new ArgumentNullException(nameof(categoryService));
            _unitService = unitService ?? throw new ArgumentNullException(nameof(unitService));
            _groupService = groupService ?? throw new ArgumentNullException(nameof(groupService));
            _currencyService = currencyService ?? throw new ArgumentNullException(nameof(currencyService));
            _taxService = taxService ?? throw new ArgumentNullException(nameof(taxService));
            _discountService = discountService ?? throw new ArgumentNullException(nameof(discountService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
            _companyService = companyService ?? throw new ArgumentNullException(nameof(companyService));
            _userService = userService ?? throw new ArgumentNullException(nameof(userService));
            _roleService = roleService ?? throw new ArgumentNullException(nameof(roleService));
            _userRoleService = userRoleService ?? throw new ArgumentNullException(nameof(userRoleService));
            _menuRoleService = menuRoleService ?? throw new ArgumentNullException(nameof(menuRoleService));
            _reportMenusService = reportMenusService ?? throw new ArgumentNullException(nameof(reportMenusService));
            _emailSettingService = emailSettingService ?? throw new ArgumentNullException(nameof(emailSettingService));
            _themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));
            _languageService = languageService ?? throw new ArgumentNullException(nameof(languageService));
            _translationService = translationService ?? throw new ArgumentNullException(nameof(translationService));
            _reportService = reportService ?? throw new ArgumentNullException(nameof(reportService));
            _burmeseAssistantService = burmeseAssistantService ?? throw new ArgumentNullException(nameof(burmeseAssistantService));

            InitializeComponent();
            InitializeListPages();
            InitializeNavigation();
            UpdateUserInfo();
            ApplyUserPreferences();
        }

        private void InitializeComponent()
        {
            // Form setup
            this.Text = "MMNext POS";
            this.Size = new System.Drawing.Size(1200, 800);
            this.MinimumSize = new System.Drawing.Size(1000, 700);
            this.StartPosition = FormStartPosition.CenterScreen;

            // Create navigation elements
            _navigationList = new ListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                IntegralHeight = false,
                Font = BrandTheme.BodyFont,
                ItemHeight = BrandTheme.NavItemHeight,
                BackColor = BrandTheme.Sidebar,
                ForeColor = BrandTheme.SidebarText,
                DrawMode = DrawMode.OwnerDrawVariable,
                ScrollAlwaysVisible = true,
                Cursor = Cursors.Hand
            };
            _navigationList.DrawItem += DrawNavigationItem;
            _navigationList.MeasureItem += MeasureNavigationItem;
            _navigationList.MouseClick += OnNavigationMouseClick;
            _navigationList.KeyDown += OnNavigationKeyDown;
            ThemeManager.ThemeChanged += _ => _navigationList.Invalidate();
            FormLocalizer.LanguageChanged += () => _navigationList.Invalidate();
            _navigationList.MouseMove += (s, e) =>
            {
                var index = _navigationList.IndexFromPoint(e.Location);
                if (index != _navHoverIndex)
                {
                    _navHoverIndex = index;
                    _navigationList.Invalidate();
                }
            };
            _navigationList.MouseLeave += (s, e) =>
            {
                _navHoverIndex = -1;
                _navigationList.Invalidate();
            };
            _navigationList.SelectedIndexChanged += (s, e) => OnNavigationSelectionChanged();

            // User info is a sidebar button: name + role, opening
            // Settings > Account (change password, language, logout).
            var userInfoPanel = new NativePanel
            {
                Dock = DockStyle.Top,
                Height = 64,
                BorderStyle = BorderStyle.None,
                Padding = new Padding(12, 4, 12, 10),
                Appearance = { BackColor = BrandTheme.Sidebar }
            };

            _userInfoButton = new NativeButton
            {
                Dock = DockStyle.Fill,
                Text = "Loading...",
                AccessibleName = "Open account settings",
                AccessibleDescription = "Open Settings > Account",
                ToolTip = "Account settings",
                Font = BrandTheme.SmallFont,
                Padding = new Padding(12, 4, 12, 4),
                TextAlign = System.Drawing.ContentAlignment.MiddleLeft,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Near, VAlignment = NativeVertAlignment.Center } }
            };
            BrandTheme.StyleSidebarButton(_userInfoButton);
            _userInfoButton.Click += (s, e) => OpenAccountPage();
            userInfoPanel.Controls.Add(_userInfoButton);

            // Sidebar: user info on top, navigation pane filling the rest.
            _sidebarPanel = new NativePanel
            {
                Dock = DockStyle.Left,
                Width = 276,
                MinimumSize = new System.Drawing.Size(220, 0),
                BorderStyle = BorderStyle.None,
                Appearance = { BackColor = BrandTheme.Sidebar }
            };
            // Brand header: real logo + app name at the top of the sidebar.
            var brandPanel = new GradientHeaderPanel
            {
                Dock = DockStyle.Top,
                Height = 84,
                Padding = new Padding(16, 12, 16, 14)
            };
            var brandLogo = BrandAssets.CreateLogoBox(56);
            brandLogo.Dock = DockStyle.Left;
            brandLogo.Width = 56;
            var brandTitle = new NativeLabel
            {
                Dock = DockStyle.Fill,
                Text = "MMNext POS",
                Font = BrandTheme.HeadingFont,
                BackColor = System.Drawing.Color.Transparent,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Near, VAlignment = NativeVertAlignment.Center }, ForeColor = System.Drawing.Color.White },
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Padding = new Padding(12, 0, 0, 0)
            };
            brandPanel.Controls.Add(brandTitle);
            brandPanel.Controls.Add(brandLogo);

            // Docking runs in reverse add order: the Fill list must be added
            // FIRST, then the Top panels, or the list fills the whole sidebar
            // and its top menu rows hide behind the brand/user panels.
            _sidebarPanel.Controls.Add(_navigationList);
            _sidebarPanel.Controls.Add(userInfoPanel);
            _sidebarPanel.Controls.Add(brandPanel);

            // Main content container
            _mainContainer = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = BrandTheme.Cream,
                Padding = new Padding(16)
            };
            this.BackColor = BrandTheme.Cream;
            this.ForeColor = BrandTheme.Text;

            // Commercial POS status bar: cashier, terminal, clock, connection.
            var statusBar = new StatusStrip
            {
                Dock = DockStyle.Bottom,
                BackColor = BrandTheme.PrimaryDark,
                ForeColor = System.Drawing.Color.White,
                Font = BrandTheme.SmallStrongFont,
                SizingGrip = false,
                Padding = new Padding(10, 4, 10, 4)
            };
            var cashierItem = new ToolStripStatusLabel { Text = "👤 Cashier: -", ForeColor = System.Drawing.Color.White };
            var terminalItem = new ToolStripStatusLabel { Text = $"🖥 Terminal: {Environment.MachineName}", ForeColor = System.Drawing.Color.White };
            var connectionItem = new ToolStripStatusLabel { Text = "● Online / Local DB", ForeColor = BrandTheme.Accent };
            var clockItem = new ToolStripStatusLabel { Text = DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss"), ForeColor = System.Drawing.Color.White, Alignment = ToolStripItemAlignment.Right };
            statusBar.Items.Add(cashierItem);
            statusBar.Items.Add(new ToolStripSeparator());
            statusBar.Items.Add(terminalItem);
            statusBar.Items.Add(new ToolStripSeparator());
            statusBar.Items.Add(connectionItem);
            statusBar.Items.Add(clockItem);
            var clockTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            clockTimer.Tick += (s, e) =>
            {
                clockItem.Text = DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss");
                cashierItem.Text = $"👤 Cashier: {_userInfoButton.Text.Replace("\n", " · ")}";
            };
            clockTimer.Start();
            Disposed += (s, e) => clockTimer.Dispose();

            this.Controls.Add(_mainContainer);
            this.Controls.Add(_sidebarPanel);
            this.Controls.Add(statusBar);

            Resize += (s, e) => ApplyResponsiveShell();
            ApplyResponsiveShell();
        }

        /// <summary>
        /// Sidebar and content padding shrink on narrower windows so
        /// pages keep usable width; full size on wide screens.
        /// </summary>
        private void ApplyResponsiveShell()
        {
            if (_sidebarPanel == null || _mainContainer == null)
                return;
            var sidebarWidth = Width < 1120 ? 228 : Width < 1440 ? 256 : 276;
            if (_sidebarPanel.Width != sidebarWidth)
                _sidebarPanel.Width = sidebarWidth;
            var padding = Width < 1120 ? 10 : 16;
            if (_mainContainer.Padding.All != padding)
                _mainContainer.Padding = new Padding(padding);
        }

        private void MeasureNavigationItem(object? sender, MeasureItemEventArgs e)
        {
            e.ItemHeight = e.Index >= 0 && e.Index < _navEntries.Count && _navEntries[e.Index].IsHeader
                ? 42
                : BrandTheme.NavItemHeight;
        }

        private void OnNavigationSelectionChanged()
        {
            if (_rebuildingNav)
                return;
            var index = _navigationList.SelectedIndex;
            if (index < 0 || index >= _navEntries.Count)
                return;
            var entry = _navEntries[index];
            // Header rows only toggle their group; the open page stays put.
            if (entry.IsHeader)
                return;
            _selectedPageIndex = entry.PageIndex;
            ShowNavigationPage(entry.PageIndex);
        }

        private void OnNavigationMouseClick(object? sender, MouseEventArgs e)
        {
            var index = _navigationList.IndexFromPoint(e.Location);
            if (index >= 0 && index < _navEntries.Count && _navEntries[index].IsHeader)
                ToggleNavGroup(_navEntries[index].Group);
        }

        private void OnNavigationKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode is not (Keys.Enter or Keys.Space))
                return;
            var index = _navigationList.SelectedIndex;
            if (index >= 0 && index < _navEntries.Count && _navEntries[index].IsHeader)
            {
                ToggleNavGroup(_navEntries[index].Group);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private void ToggleNavGroup(NavGroup group)
        {
            group.Expanded = !group.Expanded;
            RebuildNavigationList(focusGroup: group);
        }

        /// <summary>Flatten groups into visible rows, keeping the open page selected.</summary>
        private void RebuildNavigationList(NavGroup? focusGroup = null)
        {
            _navEntries.Clear();
            foreach (var group in _navGroups)
            {
                if (group.PageIndexes.Count == 0)
                    continue;
                _navEntries.Add(new NavEntry(group));
                if (!group.Expanded)
                    continue;
                foreach (var pageIndex in group.PageIndexes)
                    _navEntries.Add(new NavEntry(group, pageIndex, _navigationPages[pageIndex].Caption));
            }

            _rebuildingNav = true;
            try
            {
                _navigationList.BeginUpdate();
                _navigationList.Items.Clear();
                foreach (var entry in _navEntries)
                    _navigationList.Items.Add(entry);
                _navigationList.EndUpdate();

                // Reselect the open page when visible; otherwise land on the
                // header that was just toggled (its page is now hidden).
                var select = _navEntries.FindIndex(en => en.PageIndex == _selectedPageIndex && !en.IsHeader);
                if (select < 0 && focusGroup != null)
                    select = _navEntries.FindIndex(en => en.IsHeader && en.Group == focusGroup);
                if (select < 0)
                    select = _navEntries.FindIndex(en => !en.IsHeader);
                _navigationList.SelectedIndex = select;
                if (select >= 0)
                    _navigationList.TopIndex = Math.Max(0,
                        Math.Min(select, Math.Max(0, _navEntries.Count - 1)));
            }
            finally
            {
                _rebuildingNav = false;
            }

            if (_selectedPageIndex >= 0)
                ShowNavigationPage(_selectedPageIndex);
        }

        private void DrawNavigationItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _navEntries.Count) return;
            var entry = _navEntries[e.Index];
            var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            var hovered = e.Index == _navHoverIndex;

            using (var back = new System.Drawing.SolidBrush(BrandTheme.Sidebar))
            {
                e.Graphics.FillRectangle(back, e.Bounds);
            }

            if (entry.IsHeader)
            {
                // Group header: small bold caption, chevron on the right,
                // faint divider above (except at the very top).
                if (e.Index > 0)
                {
                    using var divider = new System.Drawing.Pen(
                        BrandTheme.Blend(BrandTheme.Sidebar, BrandTheme.SidebarText, 0.18));
                    e.Graphics.DrawLine(divider,
                        e.Bounds.X + 16, e.Bounds.Y, e.Bounds.Right - 16, e.Bounds.Y);
                }

                var headerColor = BrandTheme.Blend(BrandTheme.SidebarText, BrandTheme.Sidebar,
                    hovered || selected ? 0.0 : 0.35);
                var headerBounds = new System.Drawing.Rectangle(
                    e.Bounds.X + 16, e.Bounds.Y + 6, e.Bounds.Width - 56, e.Bounds.Height - 6);
                using var headerFont = BrandTheme.CaptionStrongFont;
                TextRenderer.DrawText(e.Graphics, FormLocalizer.Translate(entry.Group.Title).ToUpperInvariant(),
                    headerFont, headerBounds, headerColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

                var chevronBounds = new System.Drawing.Rectangle(
                    e.Bounds.Right - 40, e.Bounds.Y + 6, 24, e.Bounds.Height - 6);
                TextRenderer.DrawText(e.Graphics, entry.Group.Expanded ? "\u25BE" : "\u25B8",
                    headerFont, chevronBounds, headerColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            if (selected || hovered)
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var pill = new System.Drawing.Rectangle(
                    e.Bounds.X + 10, e.Bounds.Y + 3, e.Bounds.Width - 20, e.Bounds.Height - 6);
                using var path = BrandTheme.RoundedRect(pill, 8);
                using var pillBrush = new System.Drawing.SolidBrush(
                    selected
                        ? BrandTheme.SidebarSelected
                        : BrandTheme.Blend(BrandTheme.Sidebar, BrandTheme.SidebarSelected, 0.45));
                e.Graphics.FillPath(pillBrush, path);
                using (var pillBorder = new System.Drawing.Pen(
                    selected
                        ? BrandTheme.Blend(BrandTheme.Accent, BrandTheme.SidebarSelected, 0.35)
                        : BrandTheme.Blend(BrandTheme.Sidebar, BrandTheme.SidebarText, 0.28)))
                {
                    e.Graphics.DrawPath(pillBorder, path);
                }
                if (selected)
                {
                    var accentBar = new System.Drawing.Rectangle(
                        pill.X + 3, pill.Y + 9, 4, pill.Height - 18);
                    using var accentPath = BrandTheme.RoundedRect(accentBar, 2);
                    using var accent = new System.Drawing.SolidBrush(BrandTheme.Accent);
                    e.Graphics.FillPath(accent, accentPath);
                }
            }

            var textBounds = new System.Drawing.Rectangle(
                e.Bounds.X + 36, e.Bounds.Y, e.Bounds.Width - 48, e.Bounds.Height);
            using var font = selected ? BrandTheme.BodyStrongFont : BrandTheme.BodyFont;
            TextRenderer.DrawText(e.Graphics, FormLocalizer.Translate(entry.Caption), font, textBounds,
                selected
                    ? System.Drawing.Color.White
                    : BrandTheme.Blend(BrandTheme.SidebarText, BrandTheme.Sidebar, 0.12),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private void InitializeListPages()
        {
            // Core modules
            _productsListPage = new ProductsListPage(_productService, _serviceProvider);
            _customersListPage = new CustomersListPage(_customerService, _salesService, _serviceProvider);
            _salesListPage = new SalesListPage(_salesService, _saleTempService, _serviceProvider);
            _outstandingListPage = new OutstandingListPage(_outstandingService, _serviceProvider, _supplierService, _customerService);

            // Master data
            _categoriesListPage = new CategoriesListPage(_categoryService, _serviceProvider);
            _unitsListPage = new UnitsListPage(_unitService, _serviceProvider);
            _taxesListPage = new TaxesListPage(_taxService, _serviceProvider);
            _locationsListPage = new LocationsListPage(_locationService, _serviceProvider);
            _companiesListPage = new CompaniesListPage(_companyService, _serviceProvider);
            _usersListPage = new UsersListPage(_userService, _serviceProvider);
            _rolesListPage = new RolesListPage(_roleService, _serviceProvider);
            _reportMenusListPage = new ReportMenusListPage(_reportMenusService, _serviceProvider);
            _suppliersListPage = new SuppliersListPage(_supplierService, _purchaseService, _serviceProvider);

            // Transaction ListPages
            _saleTempsListPage = new SaleTempsListPage(_saleTempService, _serviceProvider);
            _salesReturnsListPage = new SalesReturnsListPage(_salesReturnService, _serviceProvider);
            _purchasesListPage = new PurchasesListPage(_purchaseService, _serviceProvider);
            _purchaseReturnsListPage = new PurchaseReturnsListPage(_purchaseReturnRepository, _serviceProvider);
            _stockMovementsListPage = new StockMovementsListPage(_inventoryService, _serviceProvider);
            _assembliesListPage = new AssembliesListPage(_inventoryService, _serviceProvider);
            _stockTransfersListPage = new StockTransfersListPage(_stockTransferService, _serviceProvider);
            _expensesListPage = new ExpensesListPage(_expenseService, _serviceProvider);
            _expenseTypesListPage = new ExpenseTypesListPage(_expenseTypeService, _serviceProvider);
            _journalVouchersListPage = _serviceProvider.GetRequiredService<JournalVouchersListPage>();
            _paymentsListPage = new PaymentsListPage(_paymentService, _serviceProvider);

            // Dashboards
            _quickSummaryDashboardPage = new QuickSummaryDashboardPage(
                _salesService, _productService, _outstandingService, _customerService, _supplierService);
            _dataViewDashboardPage = new DataViewDashboardPage(
                _salesService, _purchaseService, _expenseService, _productService, _customerService, _supplierService);
            _financialViewDashboardPage = new FinancialViewDashboardPage(
                _salesService, _purchaseService, _expenseService, _outstandingService, _customerService, _supplierService);
            _dashboardWidgetsListPage = _serviceProvider.GetRequiredService<DashboardWidgetsListPage>();
            _printerSettingsListPage = _serviceProvider.GetRequiredService<PrinterSettingsListPage>();
            _serialNumbersListPage = _serviceProvider.GetRequiredService<SerialNumbersListPage>();
            _salePriceHistoryListPage = _serviceProvider.GetRequiredService<SalePriceHistoryListPage>();
            _remoteWarehousesListPage = _serviceProvider.GetRequiredService<RemoteWarehousesListPage>();
            _starStockTransfersReceivedListPage = _serviceProvider.GetRequiredService<StarStockTransfersReceivedListPage>();
            _starSalePriceTransfersListPage = _serviceProvider.GetRequiredService<StarSalePriceTransfersListPage>();

            // Reports
            _reportsViewerForm = new ReportsViewerForm(_reportService, _serviceProvider);
            // POS standards screens (cash shift X/Z, stocktake, payment breakdown)
            _cashShiftPage = _serviceProvider.GetRequiredService<CashShiftPage>();
            _stocktakePage = _serviceProvider.GetRequiredService<StocktakePage>();
            _paymentBreakdownPage = _serviceProvider.GetRequiredService<PaymentBreakdownPage>();
            _assistantChatPage = new AssistantChatPage(_burmeseAssistantService);
            _themePickerPage = new ThemePickerPage(
                _serviceProvider.GetService<ISystemSettingService>());
            _deviceSettingsPage = _serviceProvider.GetRequiredService<DeviceSettingsPage>();
            _accountPage = CreateAccountPage();

            // System administration (resolved from DI; services not needed elsewhere here)
            _backupsListPage = _serviceProvider.GetRequiredService<BackupsListPage>();
            _superAdminForm = _serviceProvider.GetRequiredService<SuperAdminForm>();
            _connectionTestPage = _serviceProvider.GetRequiredService<ConnectionTestPage>();

            // Bulk CSV import is an Admin/Manager capability - wire buttons only for those roles.
            if (IsAdminOrManager())
            {
                _customersListPage.AddImportButton();
                _suppliersListPage.AddImportButton();
            }
        }

        private bool IsAdminOrManager()
        {
            if (!_userSession.IsAuthenticated)
            {
                return false;
            }

            return _userSession.Roles.Any(r =>
                string.Equals(r.Code, "Admin", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(r.Code, "Manager", StringComparison.OrdinalIgnoreCase));
        }

        private void BeginNavGroup(string title)
        {
            _currentNavGroup = new NavGroup(title);
            _navGroups.Add(_currentNavGroup);
        }

        private void InitializeNavigation()
        {
            if (!_userSession.IsAuthenticated)
                return;

            // Get navigation pages based on user roles
            var roleCodes = _userSession.Roles.Select(r => r.Code).ToList();
            var isAdmin = roleCodes.Any(rc => string.Equals(rc, "Admin", StringComparison.OrdinalIgnoreCase));
            var isManager = roleCodes.Any(rc => string.Equals(rc, "Manager", StringComparison.OrdinalIgnoreCase));
            var isCashier = roleCodes.Any(rc => string.Equals(rc, "Cashier", StringComparison.OrdinalIgnoreCase));
            var isWarehouse = roleCodes.Any(rc => string.Equals(rc, "Warehouse", StringComparison.OrdinalIgnoreCase));
            var isAdminOrManager = isAdmin || isManager;

            // Cashier/Warehouse can view Products/Customers but must not
            // delete records or export the full lists.
            if (!isAdminOrManager && (isCashier || isWarehouse))
            {
                _productsListPage.SetDeleteExportAllowed(false);
                _customersListPage.SetDeleteExportAllowed(false);
            }

            // Sales toolbar actions (New Sale / Hold / Resume / Return /
            // Void / Print) are built into SalesListPage itself, role-gated
            // there. Live Sale stays out: LiveSaleForm does not complete a
            // sale; New Sale is the working checkout.

            // Starman multi-site workflow buttons
            if (isAdmin || isWarehouse)
            {
                _starStockTransfersReceivedListPage.AddWorkflowButtons();
                _starSalePriceTransfersListPage.AddWorkflowButtons();
            }

            // ============ DASHBOARD (all roles) ============
            BeginNavGroup("Dashboard");
            AddNavigationPage("Dashboard", _quickSummaryDashboardPage);

            // ============ SALES ============
            BeginNavGroup("Sales");
            if (isAdmin || isManager || isCashier)
            {
                AddNavigationPage("Sales", _salesListPage);
                // Cash shift (open/close, denomination count, X/Z) - till roles
                AddNavigationPage("Cash Shift", _cashShiftPage);
            }
            if (isAdminOrManager)
            {
                AddNavigationPage("Sale Drafts", _saleTempsListPage);
                AddNavigationPage("Sales Returns", _salesReturnsListPage);
            }
            // Customers - visible to all roles
            AddNavigationPage("Customers", _customersListPage);
            if (isAdminOrManager)
            {
                AddNavigationPage("Outstanding", _outstandingListPage);
                AddNavigationPage("Sale Price History", _salePriceHistoryListPage);
            }

            // ============ INVENTORY ============
            BeginNavGroup("Inventory");
            // Products - visible to all roles
            AddNavigationPage("Products", _productsListPage);
            if (isAdminOrManager)
            {
                AddNavigationPage("Categories", _categoriesListPage);
                AddNavigationPage("Units", _unitsListPage);
                // Groups removed: duplicate of Categories for shop use.
                AddNavigationPage("Assemblies (BOM)", _assembliesListPage);
                AddNavigationPage("Serial Numbers", _serialNumbersListPage);
            }
            if (isAdmin || isManager || isWarehouse)
            {
                AddNavigationPage("Stock Movements", _stockMovementsListPage);
                AddNavigationPage("Stock Transfers", _stockTransfersListPage);
                AddNavigationPage("Stocktake", _stocktakePage);
            }
            if (isAdmin || isWarehouse)
            {
                AddNavigationPage("Received Transfers", _starStockTransfersReceivedListPage);
                AddNavigationPage("Sale Price Transfers", _starSalePriceTransfersListPage);
            }
            if (isAdminOrManager)
            {
                AddNavigationPage("Locations", _locationsListPage);
            }
            if (isAdmin)
            {
                AddNavigationPage("Remote Warehouses", _remoteWarehousesListPage);
            }

            // ============ PURCHASES ============
            BeginNavGroup("Purchases");
            if (isAdminOrManager)
            {
                AddNavigationPage("Purchases", _purchasesListPage);
                AddNavigationPage("Purchase Returns", _purchaseReturnsListPage);
                AddNavigationPage("Suppliers", _suppliersListPage);
            }

            // ============ FINANCE ============
            BeginNavGroup("Finance");
            if (isAdminOrManager)
            {
                AddNavigationPage("Financial View", _financialViewDashboardPage);
                AddNavigationPage("Expenses", _expensesListPage);
                AddNavigationPage("Expense Types", _expenseTypesListPage);
                AddNavigationPage("Journal Vouchers", _journalVouchersListPage);
                AddNavigationPage("Payments", _paymentsListPage);
                AddNavigationPage("Payment Report", _paymentBreakdownPage);
                AddNavigationPage("Taxes", _taxesListPage);
                // Discounts/Currencies removed: not wired into checkout / single-currency shop.
            }

            // ============ REPORTS ============
            BeginNavGroup("Reports");
            if (isAdminOrManager)
            {
                AddNavigationPage("Reports", _reportsViewerForm);
                // Data View / Dashboard Widgets / Report Menus removed from
                // the menu: duplicate/placeholder pages next to Dashboard,
                // Financial View and Reports. Page code is kept, only the
                // navigation entries are gone.
            }

            // ============ SETTINGS ============
            BeginNavGroup("Settings");
            // Account actions for every role (change password, language, logout)
            AddNavigationPage("Account", _accountPage);
            if (isAdminOrManager)
            {
                AddNavigationPage("Companies", _companiesListPage);
                AddNavigationPage("AI Assistant", _assistantChatPage);
            }
            if (isAdmin)
            {
                AddNavigationPage("Users", _usersListPage);
                AddNavigationPage("Roles", _rolesListPage);
                // Menu Permissions/Themes/Languages/Email Settings/Data Migrations removed:
                // fake, duplicate (Appearance), or unused pages. Code kept, menu entries gone.
                AddNavigationPage("Printers", _printerSettingsListPage);
                AddNavigationPage("Devices", _deviceSettingsPage);
                AddNavigationPage("Backups", _backupsListPage);
                AddNavigationPage("DB Connection Test", _connectionTestPage);
                // Platform-operator page: only the default tenant's admin.
                if (_userSession.CurrentUser?.TenantId == TenantConstants.DefaultTenantId)
                    AddNavigationPage("Super Admin", _superAdminForm);
            }
            // Appearance (theme picker) - every role, personal preference.
            AddNavigationPage("Appearance", _themePickerPage);

            // Open on the Dashboard (first page of the first group).
            _selectedPageIndex = _navigationPages.Count > 0 ? 0 : -1;
            RebuildNavigationList();
        }

        private void AddNavigationPage(string caption, Control content)
        {
            // Embedded child pages must be TopLevel = false, borderless, and fill the
            // content container; otherwise they float as top-level windows.
            if (content is Form form)
            {
                // EmbedInContainer is defined on AsyncFormBase; plain Forms need the
                // same TopLevel/border/dock settings applied manually.
                if (form is AsyncFormBase afb)
                    afb.EmbedInContainer();
                else
                {
                    form.TopLevel = false;
                    form.FormBorderStyle = FormBorderStyle.None;
                    form.Dock = DockStyle.Fill;
                }
                FormLocalizer.Localize(form);
            }
            content.Dock = DockStyle.Fill;
            content.Visible = false;
            _mainContainer.Controls.Add(content);
            _navigationPages.Add((caption, content));
            // Pages are registered under the current group; the visible
            // sidebar rows are flattened by RebuildNavigationList().
            _currentNavGroup?.PageIndexes.Add(_navigationPages.Count - 1);
        }

        private void ShowNavigationPage(int index)
        {
            // Suspend layout while swapping pages: no half-painted
            // intermediate frame on slower shop PCs.
            _mainContainer.SuspendLayout();
            try
            {
                for (int i = 0; i < _navigationPages.Count; i++)
                {
                    _navigationPages[i].Content.Visible = i == index;
                }
                if (index >= 0 && index < _navigationPages.Count)
                {
                    _navigationPages[index].Content.BringToFront();
                }
            }
            finally
            {
                _mainContainer.ResumeLayout(true);
            }
        }

        /// <summary>
        /// Settings > Account page: change password, UI language toggle and
        /// logout, kept off the main shell (sidebar shows name/role only).
        /// </summary>
        private Panel CreateAccountPage()
        {
            var page = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = BrandTheme.Cream,
                Padding = new Padding(24),
                AutoScroll = true
            };

            // Commercial account card: gradient header, signed-in user
            // info, then large touch actions (primary change password,
            // secondary language, danger-outline logout).
            var card = new CardPanel
            {
                Size = new System.Drawing.Size(580, 644),
                Location = new System.Drawing.Point(24, 24)
            };

            var header = new GradientHeaderPanel
            {
                Dock = DockStyle.Top,
                Height = 96,
                Padding = new Padding(24, 16, 24, 14)
            };
            var title = new NativeLabel
            {
                Text = "👤 Account",
                Dock = DockStyle.Top,
                Height = 38,
                Font = BrandTheme.TitleFont,
                ForeColor = BrandTheme.OnPrimary,
                BackColor = System.Drawing.Color.Transparent,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            var subtitle = new NativeLabel
            {
                Text = "Manage your password, language and session",
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 10.5F),
                ForeColor = BrandTheme.Accent,
                BackColor = System.Drawing.Color.Transparent,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            header.Controls.Add(subtitle);
            header.Controls.Add(title);

            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                Padding = new Padding(24, 20, 24, 20),
                Margin = new Padding(0),
                BackColor = BrandTheme.Surface
            };
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 92F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 208F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 66F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 66F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 66F));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            // Signed-in user header: initials avatar + name + roles.
            var userHeader = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0),
                BackColor = BrandTheme.Surface
            };
            userHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88F));
            userHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            var avatar = new NativeLabel
            {
                Text = "?",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 8, 14, 8),
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 22F, System.Drawing.FontStyle.Bold),
                ForeColor = BrandTheme.OnPrimary,
                BackColor = BrandTheme.Primary,
                TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            BrandTheme.ApplyRoundedCorners(avatar, 36);
            userHeader.Controls.Add(avatar, 0, 0);

            var nameStack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0),
                BackColor = BrandTheme.Surface
            };
            nameStack.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            nameStack.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            var fullNameLabel = new NativeLabel
            {
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 18F, System.Drawing.FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            var rolesLabel = new NativeLabel
            {
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 11.5F, System.Drawing.FontStyle.Bold),
                ForeColor = BrandTheme.PrimaryText,
                BackColor = BrandTheme.Surface,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            nameStack.Controls.Add(fullNameLabel, 0, 0);
            nameStack.Controls.Add(rolesLabel, 0, 1);
            userHeader.Controls.Add(nameStack, 1, 0);
            body.Controls.Add(userHeader, 0, 0);

            // User info rows: static dictionary captions, live values.
            var info = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 5,
                Margin = new Padding(0, 8, 0, 8),
                BackColor = BrandTheme.CreamAlt,
                Padding = new Padding(16, 8, 16, 8)
            };
            info.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150F));
            info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            NativeLabel InfoCaption(string text) => new()
            {
                Text = text,
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 11F, System.Drawing.FontStyle.Bold),
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.CreamAlt,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            NativeLabel InfoValue() => new()
            {
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 11.5F),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.CreamAlt,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };

            var usernameValue = InfoValue();
            var rolesValue = InfoValue();
            var emailValue = InfoValue();
            var phoneValue = InfoValue();
            var lastLoginValue = InfoValue();
            var infoRows = new (string Caption, NativeLabel Value)[]
            {
                ("Username:", usernameValue),
                ("Roles:", rolesValue),
                ("Email:", emailValue),
                ("Phone:", phoneValue),
                ("Last Login:", lastLoginValue)
            };
            for (var i = 0; i < infoRows.Length; i++)
            {
                info.RowStyles.Add(new RowStyle(SizeType.Percent, 20F));
                info.Controls.Add(InfoCaption(infoRows[i].Caption), 0, i);
                info.Controls.Add(infoRows[i].Value, 1, i);
            }
            body.Controls.Add(info, 0, 1);

            void RefreshAccountInfo()
            {
                var user = _userSession.CurrentUser;
                var roles = string.Join(", ",
                    (_userSession.Roles ?? Array.Empty<Role>())
                        .Where(r => r != null && !string.IsNullOrWhiteSpace(r.Name))
                        .Select(r => r.Name));
                var displayName = !string.IsNullOrWhiteSpace(user?.FullName)
                    ? user!.FullName
                    : user?.Username ?? "—";
                fullNameLabel.Text = displayName;
                rolesLabel.Text = string.IsNullOrWhiteSpace(roles) ? "—" : roles;
                // First text element of up to two words (not part[0],
                // which can split a surrogate pair / combining mark).
                avatar.Text = string.Concat(displayName
                    .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .Take(2)
                    .Select(part => System.Globalization.StringInfo
                        .GetNextTextElement(part).ToUpperInvariant()));
                if (avatar.Text.Length == 0 || avatar.Text == "—") avatar.Text = "?";
                usernameValue.Text = string.IsNullOrWhiteSpace(user?.Username) ? "—" : user!.Username;
                rolesValue.Text = string.IsNullOrWhiteSpace(roles) ? "—" : roles;
                emailValue.Text = string.IsNullOrWhiteSpace(user?.Email) ? "—" : user!.Email;
                phoneValue.Text = string.IsNullOrWhiteSpace(user?.Phone) ? "—" : user!.Phone!;
                lastLoginValue.Text = user?.LastLoginAt.HasValue == true
                    ? user.LastLoginAt.Value.ToString("yyyy-MM-dd HH:mm")
                    : FormLocalizer.Translate("Never");
            }

            var changePasswordButton = new NativeButton
            {
                Text = "🔑 Change Password",
                Dock = DockStyle.Fill,
                Height = 54,
                Font = BrandTheme.TouchButtonFont,
                Margin = new Padding(0, 6, 0, 6)
            };
            BrandTheme.StylePrimaryButton(changePasswordButton);
            changePasswordButton.Click += OnChangePasswordClick;
            body.Controls.Add(changePasswordButton, 0, 2);

            // UI language toggle (EN / မြန်မာ). Text format is kept exact:
            // ToggleUiLanguage/ApplyUserPreferences rewrite it directly.
            _languageButton = new NativeButton
            {
                Text = _translationService.CurrentLanguage == LanguageType.Myanmar
                    ? "Language: မြန်မာ"
                    : "Language: English",
                Dock = DockStyle.Fill,
                Height = 54,
                Font = BrandTheme.TouchButtonFont,
                ToolTip = "Switch UI language",
                Margin = new Padding(0, 6, 0, 6)
            };
            BrandTheme.StyleSecondaryButton(_languageButton);
            _languageButton.Click += (s, e) => ToggleUiLanguage();
            _languageButton.Click += (s, e) => RefreshAccountInfo();
            body.Controls.Add(_languageButton, 0, 3);

            var logoutButton = new NativeButton
            {
                Text = "⏻ Logout",
                Dock = DockStyle.Fill,
                Height = 54,
                Font = BrandTheme.TouchButtonFont,
                Margin = new Padding(0, 6, 0, 6)
            };
            BrandTheme.StyleDangerOutlineButton(logoutButton);
            logoutButton.Click += OnLogoutClick;
            body.Controls.Add(logoutButton, 0, 4);

            card.Controls.Add(body);
            card.Controls.Add(header);
            page.Controls.Add(card);

            RefreshAccountInfo();
            page.VisibleChanged += (s, e) =>
            {
                if (page.Visible) RefreshAccountInfo();
            };
            return page;
        }

        private void OpenAccountPage()
        {
            var accountPageIndex = _navigationPages.FindIndex(
                page => string.Equals(page.Caption, "Account", StringComparison.Ordinal));
            if (accountPageIndex < 0)
                return;

            var accountGroup = _navGroups.FirstOrDefault(
                group => group.PageIndexes.Contains(accountPageIndex));
            if (accountGroup != null)
                accountGroup.Expanded = true;

            _selectedPageIndex = accountPageIndex;
            RebuildNavigationList(focusGroup: accountGroup);
        }

        private void UpdateUserInfo()
        {
            if (_userInfoButton != null && _userSession.IsAuthenticated)
            {
                var roles = string.Join(", ", _userSession.Roles.Select(r => r.Name));
                _userInfoButton.Text = $"{_userSession.CurrentUser?.FullName ?? _userSession.CurrentUser?.Username}\r\n{roles}";
            }
        }

        private async void ApplyUserPreferences()
        {
            try
            {
                // Apply default theme
                var defaultTheme = await _themeService.GetDefaultAsync();
                if (defaultTheme != null)
                {
                    await _themeService.ApplyThemeAsync(defaultTheme);
                }

                // Apply default language (set thread culture AND drive the UI
                // translation service). A language the user toggled on this
                // device wins over the database default, so the Account
                // toggle is not undone on every login.
                var defaultLanguage = FormLocalizer.HasPersistedPreference
                    ? null
                    : await _languageService.GetDefaultAsync();
                if (defaultLanguage != null && !string.IsNullOrEmpty(defaultLanguage.CultureCode))
                {
                    try
                    {
                        var culture = new System.Globalization.CultureInfo(defaultLanguage.CultureCode);
                        System.Threading.Thread.CurrentThread.CurrentUICulture = culture;
                        System.Threading.Thread.CurrentThread.CurrentCulture = culture;

                        _translationService.SetLanguage(culture.TwoLetterISOLanguageName == "my"
                            ? LanguageType.Myanmar
                            : LanguageType.English);
                        if (_languageButton != null)
                        {
                            _languageButton.Text = _translationService.CurrentLanguage == LanguageType.Myanmar ? "Language: မြန်မာ" : "Language: English";
                        }
                    }
                    catch
                    {
                        // Invalid culture code, ignore
                    }
                }
            }
            catch (Exception ex)
            {
                // Log but don't crash
                System.Diagnostics.Debug.WriteLine($"Failed to apply user preferences: {ex.Message}");
            }
        }

        private void OpenLiveSaleDialog()
        {
            using var dialog = _serviceProvider.GetService<LiveSaleForm>();
            if (dialog != null && dialog.ShowDialog(this) == DialogResult.OK)
            {
                // Refresh sales list if needed
                _ = _salesListPage.LoadAsync();
            }
        }

        private void OnChangePasswordClick(object? sender, EventArgs e)
        {
            using var dialog = _serviceProvider.GetService<ChangePasswordForm>();
            if (dialog == null)
            {
                // Was a silent no-op: the button appeared broken.
                ShowError("Change password is not available.");
                return;
            }
            dialog.ShowDialog(this);
        }

        /// <summary>Toggle the UI between English and Myanmar (all open forms re-localize automatically).</summary>
        private void ToggleUiLanguage()
        {
            var next = _translationService.CurrentLanguage == LanguageType.English
                ? LanguageType.Myanmar
                : LanguageType.English;

            _translationService.SetLanguage(next);
            // Persist per device so the next start (login included)
            // opens in the same language; also sets thread culture.
            FormLocalizer.SavePersistedLanguage(next);
            if (_languageButton != null)
            {
                _languageButton.Text = next == LanguageType.Myanmar ? "Language: မြန်မာ" : "Language: English";
            }
        }

        private void OnLogoutClick(object? sender, EventArgs e)
        {
            if (ShowConfirm("Are you sure you want to logout?", "Confirm Logout"))
            {
                // Clear user session
                _userSession.Clear();

                // Close MainForm and return to LoginForm
                this.DialogResult = DialogResult.Abort; // Special code for logout
                this.Close();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _productsListPage != null)
            {
                // Dispose core list pages
                _productsListPage.Dispose();
                _customersListPage.Dispose();
                _salesListPage.Dispose();
                _outstandingListPage.Dispose();

                // Dispose master data list pages
                _categoriesListPage.Dispose();
                _unitsListPage.Dispose();
                _taxesListPage.Dispose();
                _locationsListPage.Dispose();
                _companiesListPage.Dispose();
                _usersListPage.Dispose();
                _rolesListPage.Dispose();
                _reportMenusListPage.Dispose();
                _suppliersListPage.Dispose();

                // Dispose transaction list pages
                _saleTempsListPage.Dispose();
                _salesReturnsListPage.Dispose();
                _purchasesListPage.Dispose();
                _purchaseReturnsListPage.Dispose();
                _stockMovementsListPage.Dispose();
                _assembliesListPage.Dispose();
                _stockTransfersListPage.Dispose();
                _expensesListPage.Dispose();
                _expenseTypesListPage.Dispose();
                _journalVouchersListPage.Dispose();
                _paymentsListPage.Dispose();

                // Dispose dashboards and registers
                _quickSummaryDashboardPage?.Dispose();
                _dataViewDashboardPage?.Dispose();
                _financialViewDashboardPage?.Dispose();
                _dashboardWidgetsListPage?.Dispose();
                _printerSettingsListPage?.Dispose();
                _serialNumbersListPage?.Dispose();
                _salePriceHistoryListPage?.Dispose();
                _remoteWarehousesListPage?.Dispose();
                _starStockTransfersReceivedListPage?.Dispose();
                _starSalePriceTransfersListPage?.Dispose();

                // Dispose reports viewer
                _reportsViewerForm.Dispose();
                _cashShiftPage?.Dispose();
                _stocktakePage?.Dispose();
                _paymentBreakdownPage?.Dispose();

                // Dispose system administration screens
                _backupsListPage?.Dispose();
                _superAdminForm?.Dispose();
                _connectionTestPage?.Dispose();

                // Dispose navigation
                _navigationList?.Dispose();
                _mainContainer?.Dispose();
                _sidebarPanel?.Dispose();
                _userInfoButton?.Dispose();

                _productsListPage = null!;
                _customersListPage = null!;
                _salesListPage = null!;
                _outstandingListPage = null!;
                _categoriesListPage = null!;
                _unitsListPage = null!;
                _taxesListPage = null!;
                _locationsListPage = null!;
                _companiesListPage = null!;
                _usersListPage = null!;
                _rolesListPage = null!;
                _reportMenusListPage = null!;
                _suppliersListPage = null!;
                _saleTempsListPage = null!;
                _salesReturnsListPage = null!;
                _purchasesListPage = null!;
                _purchaseReturnsListPage = null!;
                _stockMovementsListPage = null!;
                _assembliesListPage = null!;
                _stockTransfersListPage = null!;
                _expensesListPage = null!;
                _expenseTypesListPage = null!;
                _journalVouchersListPage = null!;
                _paymentsListPage = null!;
                _reportsViewerForm = null!;
                _backupsListPage = null!;
                _superAdminForm = null!;
                _connectionTestPage = null!;
                _navigationList = null!;
                _mainContainer = null!;
                _sidebarPanel = null!;
                _quickSummaryDashboardPage = null!;
                _dataViewDashboardPage = null!;
                _financialViewDashboardPage = null!;
                _dashboardWidgetsListPage = null!;
                _printerSettingsListPage = null!;
                _serialNumbersListPage = null!;
                _salePriceHistoryListPage = null!;
                _remoteWarehousesListPage = null!;
                _starStockTransfersReceivedListPage = null!;
                _starSalePriceTransfersListPage = null!;
            }
            base.Dispose(disposing);
        }
    }
}
