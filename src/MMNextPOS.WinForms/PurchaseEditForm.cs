using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public partial class PurchaseEditForm : EditFormBase
    {
        private readonly IPurchaseService _purchaseService;
        private readonly ISupplierService _supplierService;
        private readonly IProductService _productService;
        private readonly ILocationService _locationService;
        private readonly BindingList<PurchaseLineEditorRow> _lineItems = new();
        private readonly Dictionary<int, Product> _productsById = new();
        private List<Product> _products = new();
        private Purchase _purchase = new() { PurchaseDate = DateTime.Today, Status = "Active" };
        private bool _isNew = true;
        private bool _isLoading;
        private bool _isReady;
        private bool _canEditLines;
        private bool _linesChanged;

        private TextEdit _invoiceNoEdit = null!;
        private LookUpEdit _supplierLookup = null!;
        private DateEdit _purchaseDateEdit = null!;
        private SpinEdit _totalAmountEdit = null!;
        private SpinEdit _discountAmountEdit = null!;
        private SpinEdit _taxAmountEdit = null!;
        private SpinEdit _netAmountEdit = null!;
        private SpinEdit _paidAmountEdit = null!;
        private ComboBoxEdit _statusCombo = null!;
        private LookUpEdit _locationLookup = null!;
        private MemoEdit _notesEdit = null!;
        private GridControl _detailsGrid = null!;
        private GridView _detailsView = null!;
        private RepositoryItemLookUpEdit _productLookupEdit = null!;
        private SimpleButton _addLineButton = null!;
        private SimpleButton _removeLineButton = null!;
        private LabelControl _lineStatusLabel = null!;

        public PurchaseEditForm(
            IPurchaseService purchaseService,
            ISupplierService supplierService,
            IProductService productService,
            ILocationService locationService)
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));

            InitializeComponent();
            _purchaseDateEdit.EditValue = DateTime.Today;
            _statusCombo.Text = "Active";
            Shown += async (_, _) => await RunAsync(LoadReferenceDataAsync);
        }

        public bool LinesChanged => _linesChanged;

        private void InitializeComponent()
        {
            Text = "New Purchase Order";
            Size = new Size(1120, 820);
            MinimumSize = new Size(950, 650);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;

            _invoiceNoEdit = new TextEdit
            {
                Dock = DockStyle.Fill,
                Properties = { ReadOnly = true, NullValuePrompt = "Generated when saved" }
            };
            _supplierLookup = new LookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = nameof(Supplier.Name),
                    ValueMember = nameof(Supplier.Id),
                    NullText = "Select supplier...",
                    ShowHeader = true,
                    AutoHeight = false,
                    SearchMode = SearchMode.AutoFilter,
                    BestFitMode = BestFitMode.BestFitResizePopup
                }
            };
            _supplierLookup.Properties.Columns.Add(new LookUpColumnInfo(nameof(Supplier.Name), "Supplier"));
            _supplierLookup.Properties.Columns.Add(new LookUpColumnInfo(nameof(Supplier.Phone), "Phone"));

            _purchaseDateEdit = new DateEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    AutoHeight = false,
                    CalendarView = DevExpress.XtraEditors.Repository.CalendarView.Classic
                }
            };
            _locationLookup = new LookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = nameof(Location.Name),
                    ValueMember = nameof(Location.Id),
                    NullText = "Select location...",
                    ShowHeader = false,
                    AutoHeight = false,
                    SearchMode = SearchMode.AutoFilter
                }
            };

            _totalAmountEdit = CreateAmountEdit(readOnly: true);
            _discountAmountEdit = CreateAmountEdit();
            _taxAmountEdit = CreateAmountEdit();
            _netAmountEdit = CreateAmountEdit(readOnly: true);
            _paidAmountEdit = CreateAmountEdit();
            _statusCombo = new ComboBoxEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    AutoHeight = false,
                    TextEditStyle = TextEditStyles.DisableTextEditor,
                    Items = { "Active", "Hold", "Returned", "Cancelled" }
                }
            };
            _notesEdit = new MemoEdit
            {
                Dock = DockStyle.Fill,
                Properties = { AutoHeight = false, MaxLength = 500 }
            };

            var headerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 6,
                Padding = new Padding(8)
            };
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            for (var row = 0; row < 5; row++)
            {
                headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            }
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            AddHeaderField(headerLayout, "PO Number:", _invoiceNoEdit, 0, 0);
            AddHeaderField(headerLayout, "Supplier *:", _supplierLookup, 2, 0);
            AddHeaderField(headerLayout, "Date *:", _purchaseDateEdit, 0, 1);
            AddHeaderField(headerLayout, "Location:", _locationLookup, 2, 1);
            AddHeaderField(headerLayout, "Subtotal:", _totalAmountEdit, 0, 2);
            AddHeaderField(headerLayout, "Discount:", _discountAmountEdit, 2, 2);
            AddHeaderField(headerLayout, "Tax:", _taxAmountEdit, 0, 3);
            AddHeaderField(headerLayout, "Net Amount:", _netAmountEdit, 2, 3);
            AddHeaderField(headerLayout, "Paid Amount:", _paidAmountEdit, 0, 4);
            AddHeaderField(headerLayout, "Status:", _statusCombo, 2, 4);
            headerLayout.Controls.Add(CreateLabel("Notes:"), 0, 5);
            headerLayout.Controls.Add(_notesEdit, 1, 5);
            headerLayout.SetColumnSpan(_notesEdit, 3);

            _detailsGrid = new GridControl { Dock = DockStyle.Fill };
            _detailsView = new GridView(_detailsGrid)
            {
                OptionsSelection = { MultiSelect = false },
                OptionsView = { ShowGroupPanel = false, EnableAppearanceEvenRow = true, EnableAppearanceOddRow = true },
                GridControl = _detailsGrid
            };
            _detailsGrid.MainView = _detailsView;
            _detailsGrid.ViewCollection.Add(_detailsView);

            _productLookupEdit = new RepositoryItemLookUpEdit
            {
                DisplayMember = nameof(Product.Name),
                ValueMember = nameof(Product.Id),
                NullText = "Select product...",
                SearchMode = SearchMode.AutoFilter,
                AutoHeight = false,
                BestFitMode = BestFitMode.BestFitResizePopup
            };
            _productLookupEdit.Columns.Add(new LookUpColumnInfo(nameof(Product.Name), "Product"));
            _productLookupEdit.Columns.Add(new LookUpColumnInfo(nameof(Product.Sku), "SKU"));
            _detailsGrid.RepositoryItems.Add(_productLookupEdit);

            var quantityEdit = new RepositoryItemSpinEdit { MinValue = 1, MaxValue = 999999, IsFloatValue = false };
            var moneyEdit = new RepositoryItemSpinEdit { MinValue = 0m, MaxValue = 999999999m, IsFloatValue = true, Increment = 0.01m };
            var lineAmountEdit = new RepositoryItemSpinEdit { MinValue = 0m, MaxValue = 999999999m, IsFloatValue = true, Increment = 0.01m };
            _detailsGrid.RepositoryItems.AddRange(new RepositoryItem[] { quantityEdit, moneyEdit, lineAmountEdit });

            _detailsView.Columns.AddRange(new[]
            {
                new GridColumn { FieldName = nameof(PurchaseLineEditorRow.ProductId), Caption = "Product", Width = 320, Visible = true, ColumnEdit = _productLookupEdit },
                new GridColumn { FieldName = nameof(PurchaseLineEditorRow.Quantity), Caption = "Ordered Qty", Width = 100, Visible = true, ColumnEdit = quantityEdit },
                new GridColumn { FieldName = nameof(PurchaseLineEditorRow.ReceivedQuantity), Caption = "Received", Width = 90, Visible = true },
                new GridColumn { FieldName = nameof(PurchaseLineEditorRow.UnitPrice), Caption = "Unit Cost", Width = 120, Visible = true, DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric }, ColumnEdit = moneyEdit },
                new GridColumn { FieldName = nameof(PurchaseLineEditorRow.DiscountAmount), Caption = "Line Discount", Width = 120, Visible = true, DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric }, ColumnEdit = lineAmountEdit },
                new GridColumn { FieldName = nameof(PurchaseLineEditorRow.TaxAmount), Caption = "Line Tax", Width = 110, Visible = true, DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric }, ColumnEdit = lineAmountEdit },
                new GridColumn { FieldName = nameof(PurchaseLineEditorRow.LineTotal), Caption = "Line Total", Width = 130, Visible = true, DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric }, OptionsColumn = { ReadOnly = true } }
            });
            _detailsView.CellValueChanged += DetailsView_CellValueChanged;
            _detailsGrid.DataSource = _lineItems;

            _addLineButton = new SimpleButton { Text = "Add Product", Width = 120, Height = 30, Location = new Point(8, 5) };
            _addLineButton.Click += (_, _) => AddLine();
            _removeLineButton = new SimpleButton { Text = "Remove Line", Width = 120, Height = 30, Location = new Point(136, 5) };
            _removeLineButton.Click += (_, _) => RemoveSelectedLine();
            _lineStatusLabel = new LabelControl
            {
                AutoSizeMode = LabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Padding = new Padding(8, 0, 0, 0),
                Text = "Purchase orders do not add stock; inventory changes when goods are received."
            };
            var lineToolbar = new PanelControl
            {
                Dock = DockStyle.Top,
                Height = 40,
                BorderStyle = BorderStyles.NoBorder
            };
            lineToolbar.Controls.Add(_addLineButton);
            lineToolbar.Controls.Add(_removeLineButton);
            var linePanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyles.NoBorder
            };
            linePanel.Controls.Add(_detailsGrid);
            linePanel.Controls.Add(lineToolbar);

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(10)
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 270));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            mainLayout.Controls.Add(headerLayout, 0, 0);
            mainLayout.Controls.Add(linePanel, 0, 1);
            mainLayout.Controls.Add(_lineStatusLabel, 0, 2);
            Controls.Add(mainLayout);

            _discountAmountEdit.ValueChanged += (_, _) => RefreshTotals();
            _taxAmountEdit.ValueChanged += (_, _) => RefreshTotals();
            _supplierLookup.EditValueChanged += (_, _) => UpdateSaveButtonState();
            _purchaseDateEdit.EditValueChanged += (_, _) => UpdateSaveButtonState();
            _statusCombo.SelectedIndexChanged += (_, _) => UpdateSaveButtonState();
            _paidAmountEdit.ValueChanged += (_, _) => UpdateSaveButtonState();
            _cancelButton.DialogResult = DialogResult.Cancel;
            _okButton.DialogResult = DialogResult.None;
            _okButton.Enabled = false;
        }

        protected override bool ValidateForm()
        {
            _detailsView.CloseEditor();
            _detailsView.UpdateCurrentRow();

            if (!_isReady)
            {
                ShowError("Purchase details are still loading. Please wait and try again.");
                return false;
            }

            if (_supplierLookup.EditValue == null || !int.TryParse(_supplierLookup.EditValue.ToString(), out var supplierId) || supplierId <= 0)
            {
                ShowError("Select a supplier.");
                return false;
            }

            if (_purchaseDateEdit.EditValue == null || _purchaseDateEdit.DateTime == DateTime.MinValue)
            {
                ShowError("Select a purchase date.");
                return false;
            }

            if (_lineItems.Count == 0 && (_isNew || _linesChanged))
            {
                ShowError("Add at least one product line.");
                return false;
            }

            if (_lineItems.Any(line => line.ProductId <= 0 || !_productsById.ContainsKey(line.ProductId)))
            {
                ShowError("Select a valid product for every purchase line.");
                return false;
            }

            if (_lineItems.Any(line => line.Quantity <= 0 || line.UnitPrice < 0m || line.DiscountAmount < 0m || line.TaxAmount < 0m))
            {
                ShowError("Quantities must be positive and line amounts cannot be negative.");
                return false;
            }

            if (_lineItems.GroupBy(line => line.ProductId).Any(group => group.Count() > 1))
            {
                ShowError("Use one line per product. Remove duplicate product lines before saving.");
                return false;
            }

            if (!_isNew && _linesChanged && !FinancialTotalsMatchOriginal())
            {
                ShowError("Saved supplier and financial terms cannot be changed until the linked supplier balance and payment records can be reconciled.");
                return false;
            }

            if ((_isNew || _linesChanged)
                && (_paidAmountEdit.Value < 0m || _paidAmountEdit.Value > _netAmountEdit.Value))
            {
                ShowError("Paid amount must be between zero and the net amount.");
                return false;
            }

            if (_statusCombo.Enabled && string.IsNullOrWhiteSpace(_statusCombo.Text))
            {
                ShowError("Select a purchase status.");
                return false;
            }

            return true;
        }

        public override void LoadEntityData(object entity)
        {
            _purchase = entity as Purchase ?? throw new ArgumentException("Entity must be a Purchase.", nameof(entity));
            _isNew = _purchase.Id == 0;
            ApplyPurchaseToControls();
        }

        public override void SaveEntityData(object entity)
        {
            var purchase = entity as Purchase ?? throw new ArgumentException("Entity must be a Purchase.", nameof(entity));
            if (_isNew)
            {
                purchase.InvoiceNo = string.Empty;
                purchase.Status = "Active";
                purchase.SupplierId = Convert.ToInt32(_supplierLookup.EditValue);
                purchase.PurchaseDate = _purchaseDateEdit.DateTime;
                purchase.TotalAmount = _totalAmountEdit.Value;
                purchase.DiscountAmount = _discountAmountEdit.Value;
                purchase.TaxAmount = _taxAmountEdit.Value;
                purchase.NetAmount = _netAmountEdit.Value;
                purchase.PaidAmount = _paidAmountEdit.Value;
                purchase.LocationId = _locationLookup.EditValue == null ? null : Convert.ToInt32(_locationLookup.EditValue);
            }
            purchase.Notes = string.IsNullOrWhiteSpace(_notesEdit.Text) ? null : _notesEdit.Text.Trim();
        }

        public IReadOnlyList<PurchaseDetail> GetPurchaseDetails()
        {
            _detailsView.CloseEditor();
            _detailsView.UpdateCurrentRow();
            return _lineItems.Select(line => new PurchaseDetail
            {
                PurchaseId = _purchase.Id,
                ProductId = line.ProductId,
                Quantity = line.Quantity,
                ReceivedQuantity = line.ReceivedQuantity,
                UnitPrice = line.UnitPrice,
                DiscountAmount = line.DiscountAmount,
                TaxAmount = line.TaxAmount,
                LineTotal = line.LineTotal
            }).ToList();
        }

        private async Task LoadReferenceDataAsync(CancellationToken cancellationToken)
        {
            var suppliersTask = _supplierService.GetAllAsync(cancellationToken);
            var locationsTask = _locationService.GetAllAsync(cancellationToken);
            var productsTask = _productService.GetAllAsync(cancellationToken);
            await Task.WhenAll(suppliersTask, locationsTask, productsTask);

            _supplierLookup.Properties.DataSource = await suppliersTask;
            _locationLookup.Properties.DataSource = await locationsTask;
            _products = (await productsTask).ToList();
            _productsById.Clear();
            foreach (var product in _products)
            {
                _productsById[product.Id] = product;
            }
            _productLookupEdit.DataSource = _products;
            ApplyPurchaseToControls();

            IReadOnlyList<PurchaseDetail> details = _purchase.Id > 0
                ? await _purchaseService.GetPurchaseDetailsAsync(_purchase.Id, cancellationToken)
                : Array.Empty<PurchaseDetail>();

            _canEditLines = _purchase.Id == 0
                || (_purchase.Status == "Active" && details.All(detail => detail.ReceivedQuantity == 0));
            _isLoading = true;
            _lineItems.Clear();
            foreach (var detail in details)
            {
                _lineItems.Add(new PurchaseLineEditorRow
                {
                    ProductId = detail.ProductId,
                    Quantity = detail.Quantity,
                    ReceivedQuantity = detail.ReceivedQuantity,
                    UnitPrice = detail.UnitPrice,
                    DiscountAmount = detail.DiscountAmount,
                    TaxAmount = detail.TaxAmount
                });
            }
            _isLoading = false;
            _detailsView.OptionsBehavior.ReadOnly = !_canEditLines;
            _addLineButton.Enabled = _canEditLines;
            _removeLineButton.Enabled = _canEditLines;
            _lineStatusLabel.Text = _canEditLines
                ? (_isNew
                    ? "Purchase orders do not add stock; inventory changes when goods are received."
                    : "Saved supplier and financial terms stay fixed; line edits must keep the original order totals. Inventory changes only when goods are received.")
                : "Lines are locked because this order is not an unreceived Active purchase.";
            _linesChanged = false;
            _isReady = true;
            RefreshTotals();
            UpdateSaveButtonState();
        }

        private void ApplyPurchaseToControls()
        {
            Text = _purchase.Id == 0 ? "New Purchase Order" : $"Edit Purchase Order - {_purchase.InvoiceNo}";
            _invoiceNoEdit.Text = _purchase.InvoiceNo;
            _supplierLookup.EditValue = _purchase.SupplierId > 0 ? _purchase.SupplierId : null;
            _purchaseDateEdit.EditValue = _purchase.PurchaseDate == DateTime.MinValue ? DateTime.Today : _purchase.PurchaseDate;
            _totalAmountEdit.Value = _purchase.TotalAmount;
            _discountAmountEdit.Value = _purchase.DiscountAmount;
            _taxAmountEdit.Value = _purchase.TaxAmount;
            _netAmountEdit.Value = _purchase.NetAmount;
            _paidAmountEdit.Value = _purchase.PaidAmount;
            _locationLookup.EditValue = _purchase.LocationId;
            _notesEdit.Text = _purchase.Notes ?? string.Empty;

            _supplierLookup.Enabled = _isNew;
            _purchaseDateEdit.Enabled = _isNew;
            _locationLookup.Enabled = _isNew;
            _discountAmountEdit.Enabled = _isNew;
            _taxAmountEdit.Enabled = _isNew;
            _paidAmountEdit.Enabled = _isNew;

            var status = string.IsNullOrWhiteSpace(_purchase.Status) ? "Active" : _purchase.Status;
            if (!_statusCombo.Properties.Items.Contains(status))
            {
                _statusCombo.Properties.Items.Add(status);
            }
            _statusCombo.Text = status;
            _statusCombo.Enabled = false;
        }

        private void AddLine()
        {
            if (!_canEditLines) return;
            _lineItems.Add(new PurchaseLineEditorRow { Quantity = 1 });
            _linesChanged = true;
            RefreshTotals();
            UpdateSaveButtonState();
        }

        private void RemoveSelectedLine()
        {
            if (!_canEditLines || _detailsView.FocusedRowHandle < 0) return;
            if (_detailsView.GetRow(_detailsView.FocusedRowHandle) is not PurchaseLineEditorRow selected) return;
            _lineItems.Remove(selected);
            _linesChanged = true;
            RefreshTotals();
            UpdateSaveButtonState();
        }

        private void DetailsView_CellValueChanged(object? sender, DevExpress.XtraGrid.Views.Base.CellValueChangedEventArgs e)
        {
            if (_isLoading) return;
            _linesChanged = true;
            _detailsView.RefreshRow(e.RowHandle);
            RefreshTotals();
            UpdateSaveButtonState();
        }

        private void RefreshTotals()
        {
            if (!_isNew && !_linesChanged)
            {
                _totalAmountEdit.Value = _purchase.TotalAmount;
                _netAmountEdit.Value = _purchase.NetAmount;
            }
            else
            {
                var subtotal = _lineItems.Sum(line => line.UnitPrice * line.Quantity);
                var lineDiscounts = _lineItems.Sum(line => line.DiscountAmount);
                var lineTaxes = _lineItems.Sum(line => line.TaxAmount);
                _totalAmountEdit.Value = subtotal;
                _netAmountEdit.Value = subtotal - lineDiscounts + lineTaxes
                    - _discountAmountEdit.Value + _taxAmountEdit.Value;
            }
            if (_detailsView != null)
            {
                _detailsView.RefreshData();
            }
            UpdateSaveButtonState();
        }

        private bool FinancialTotalsMatchOriginal()
        {
            return _totalAmountEdit.Value == _purchase.TotalAmount
                && _discountAmountEdit.Value == _purchase.DiscountAmount
                && _taxAmountEdit.Value == _purchase.TaxAmount
                && _netAmountEdit.Value == _purchase.NetAmount;
        }

        private void UpdateSaveButtonState()
        {
            if (_okButton == null) return;
            var totalsMatch = _isNew || !_linesChanged || FinancialTotalsMatchOriginal();
            if (!_isNew && _linesChanged && !totalsMatch)
            {
                _lineStatusLabel.Text = "These line edits change the saved order total. Linked supplier balances and payments are not recalculated, so this edit cannot be saved.";
            }
            else if (_canEditLines)
            {
                _lineStatusLabel.Text = _isNew
                    ? "Purchase orders do not add stock; inventory changes when goods are received."
                    : "Saved supplier and financial terms stay fixed; line edits must keep the original order totals. Inventory changes only when goods are received.";
            }
            _okButton.Enabled = _isReady
                && _supplierLookup.EditValue != null
                && _purchaseDateEdit.EditValue != null
                && (_lineItems.Count > 0 || (!_isNew && !_linesChanged))
                && _lineItems.All(line => line.ProductId > 0 && _productsById.ContainsKey(line.ProductId)
                    && line.Quantity > 0 && line.UnitPrice >= 0m && line.DiscountAmount >= 0m && line.TaxAmount >= 0m)
                && !_lineItems.GroupBy(line => line.ProductId).Any(group => group.Count() > 1)
                && (!_isNew && !_linesChanged
                    || (_paidAmountEdit.Value >= 0m && _paidAmountEdit.Value <= _netAmountEdit.Value))
                && totalsMatch
                && (!_statusCombo.Enabled || !string.IsNullOrWhiteSpace(_statusCombo.Text));
        }

        private static SpinEdit CreateAmountEdit(bool readOnly = false)
        {
            return new SpinEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    AutoHeight = false,
                    MinValue = 0m,
                    MaxValue = 999999999m,
                    IsFloatValue = true,
                    Increment = 0.01m,
                    ReadOnly = readOnly,
                    DisplayFormat = { FormatType = DevExpress.Utils.FormatType.Numeric, FormatString = "c2" }
                }
            };
        }

        private static LabelControl CreateLabel(string text)
        {
            return new LabelControl
            {
                Text = text,
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Far } },
                Padding = new Padding(0, 0, 10, 0)
            };
        }

        private static void AddHeaderField(TableLayoutPanel layout, string label, Control editor, int column, int row)
        {
            layout.Controls.Add(CreateLabel(label), column, row);
            layout.Controls.Add(editor, column + 1, row);
        }

        private sealed class PurchaseLineEditorRow
        {
            public int ProductId { get; set; }
            public int Quantity { get; set; }
            public int ReceivedQuantity { get; set; }
            public decimal UnitPrice { get; set; }
            public decimal DiscountAmount { get; set; }
            public decimal TaxAmount { get; set; }
            public decimal LineTotal => (Quantity * UnitPrice) - DiscountAmount + TaxAmount;
        }
    }
}
