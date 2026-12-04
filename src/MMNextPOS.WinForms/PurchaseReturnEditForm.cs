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
    /// <summary>
    /// Creates/edits purchase returns and, in receipt mode, records cumulative quantities
    /// received back from the supplier. Each editor row retains its exact source purchase line.
    /// </summary>
    public sealed class PurchaseReturnEditForm : EditFormBase
    {
        private readonly IPurchaseReturnService _purchaseReturnService;
        private readonly IPurchaseService _purchaseService;
        private readonly ISupplierService _supplierService;
        private readonly IProductService _productService;
        private readonly BindingList<PurchaseReturnLineRow> _lines = new();
        private readonly Dictionary<int, Product> _productsById = new();
        private readonly Dictionary<int, Supplier> _suppliersById = new();
        private List<Purchase> _purchases = new();
        private PurchaseReturn _purchaseReturn = new() { ReturnDate = DateTime.Today, Status = "Active" };
        private Purchase? _selectedPurchase;
        private bool _isNew = true;
        private bool _isLoading;
        private bool _isReady;
        private bool _receiveMode;
        private bool _allowLineChanges;

        private TextEdit _returnNoEdit = null!;
        private LookUpEdit _purchaseLookup = null!;
        private TextEdit _supplierEdit = null!;
        private DateEdit _returnDateEdit = null!;
        private SpinEdit _estimatedAmountEdit = null!;
        private MemoEdit _reasonEdit = null!;
        private MemoEdit _notesEdit = null!;
        private LabelControl _statusLabel = null!;
        private LabelControl _guidanceLabel = null!;
        private GridControl _detailsGrid = null!;
        private GridView _detailsView = null!;
        private GridColumn _quantityColumn = null!;
        private GridColumn _receivedQuantityColumn = null!;

        public PurchaseReturnEditForm(
            IPurchaseReturnService purchaseReturnService,
            IPurchaseService purchaseService,
            ISupplierService supplierService,
            IProductService productService)
        {
            _purchaseReturnService = purchaseReturnService ?? throw new ArgumentNullException(nameof(purchaseReturnService));
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));

            InitializeComponent();
            _returnDateEdit.EditValue = DateTime.Today;
            _statusLabel.Text = "Status: Active";
            Shown += async (_, _) => await RunAsync(LoadReferenceDataAsync);
        }

        public bool Updated { get; private set; }

        /// <summary>Prepare this same editor as a receipt dialog for a saved return.</summary>
        public void OpenForReceipt(PurchaseReturn purchaseReturn)
        {
            _purchaseReturn = purchaseReturn ?? throw new ArgumentNullException(nameof(purchaseReturn));
            _isNew = false;
            _receiveMode = true;
            ApplyHeaderToControls();
            Text = $"Receive Purchase Return - {_purchaseReturn.ReturnNo}";
            _okButton.Text = "Save Receipt";
            _okButton.Enabled = false;
            _purchaseLookup.Enabled = false;
            _returnDateEdit.Enabled = false;
            _reasonEdit.Enabled = false;
            _notesEdit.Enabled = false;
            _guidanceLabel.Text = "Enter the cumulative quantity received for each saved return detail. The service enforces outstanding quantities.";
            if (_isReady)
            {
                _ = RunAsync(LoadSavedReturnLinesAsync);
            }
        }

        private void InitializeComponent()
        {
            Text = "New Purchase Return";
            Size = new Size(1100, 760);
            MinimumSize = new Size(900, 600);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;

            _returnNoEdit = new TextEdit
            {
                Dock = DockStyle.Fill,
                Properties = { ReadOnly = true, NullValuePrompt = "Generated when saved" }
            };
            _purchaseLookup = new LookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = nameof(Purchase.InvoiceNo),
                    ValueMember = nameof(Purchase.Id),
                    NullText = "Select a source purchase...",
                    ShowHeader = false,
                    AutoHeight = false,
                    SearchMode = SearchMode.AutoFilter,
                    BestFitMode = BestFitMode.BestFitResizePopup
                }
            };
            _purchaseLookup.Properties.Columns.Add(new LookUpColumnInfo(nameof(Purchase.InvoiceNo), "Purchase #"));
            _supplierEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { ReadOnly = true } };
            _returnDateEdit = new DateEdit
            {
                Dock = DockStyle.Fill,
                Properties = { AutoHeight = false, CalendarView = DevExpress.XtraEditors.Repository.CalendarView.Classic }
            };
            _estimatedAmountEdit = new SpinEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    AutoHeight = false,
                    MinValue = 0m,
                    MaxValue = 999999999m,
                    IsFloatValue = true,
                    Increment = 0.01m,
                    ReadOnly = true,
                    DisplayFormat = { FormatType = DevExpress.Utils.FormatType.Numeric, FormatString = "c2" }
                }
            };
            _reasonEdit = new MemoEdit { Dock = DockStyle.Fill, Properties = { AutoHeight = false, MaxLength = 500 } };
            _notesEdit = new MemoEdit { Dock = DockStyle.Fill, Properties = { AutoHeight = false, MaxLength = 500 } };
            _statusLabel = new LabelControl
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Text = "Status: Active",
                Appearance = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Near } }
            };

            var headerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 5,
                Padding = new Padding(8)
            };
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            for (var row = 0; row < 4; row++) headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            AddHeaderField(headerLayout, "Return #:", _returnNoEdit, 0, 0);
            AddHeaderField(headerLayout, "Source Purchase *:", _purchaseLookup, 2, 0);
            AddHeaderField(headerLayout, "Supplier:", _supplierEdit, 0, 1);
            AddHeaderField(headerLayout, "Return Date *:", _returnDateEdit, 2, 1);
            AddHeaderField(headerLayout, "Estimated Cost:", _estimatedAmountEdit, 0, 2);
            AddHeaderField(headerLayout, "Status:", _statusLabel, 2, 2);
            headerLayout.Controls.Add(CreateLabel("Reason:"), 0, 3);
            headerLayout.Controls.Add(_reasonEdit, 1, 3);
            headerLayout.SetRowSpan(_reasonEdit, 2);
            headerLayout.Controls.Add(CreateLabel("Notes:"), 2, 3);
            headerLayout.Controls.Add(_notesEdit, 3, 3);
            headerLayout.SetRowSpan(_notesEdit, 2);

            _detailsGrid = new GridControl { Dock = DockStyle.Fill };
            _detailsView = new GridView(_detailsGrid)
            {
                OptionsSelection = { MultiSelect = false },
                OptionsView = { ShowGroupPanel = false, EnableAppearanceEvenRow = true, EnableAppearanceOddRow = true },
                GridControl = _detailsGrid
            };
            _detailsGrid.MainView = _detailsView;
            _detailsGrid.ViewCollection.Add(_detailsView);
            var quantityEditor = new RepositoryItemSpinEdit { MinValue = 0, MaxValue = int.MaxValue, IsFloatValue = false };
            var moneyEditor = new RepositoryItemSpinEdit
            {
                MinValue = 0m,
                MaxValue = 999999999m,
                IsFloatValue = true,
                Increment = 0.01m,
                DisplayFormat = { FormatType = DevExpress.Utils.FormatType.Numeric, FormatString = "c2" }
            };
            _detailsGrid.RepositoryItems.AddRange(new RepositoryItem[] { quantityEditor, moneyEditor });
            _quantityColumn = new GridColumn
            {
                FieldName = nameof(PurchaseReturnLineRow.Quantity),
                Caption = "Return Qty",
                Width = 100,
                Visible = true,
                ColumnEdit = quantityEditor
            };
            _receivedQuantityColumn = new GridColumn
            {
                FieldName = nameof(PurchaseReturnLineRow.ReceivedQuantity),
                Caption = "Received Qty (cumulative)",
                Width = 160,
                Visible = false,
                ColumnEdit = quantityEditor,
                OptionsColumn = { ReadOnly = true }
            };
            _detailsView.Columns.AddRange(new[]
            {
                new GridColumn { FieldName = nameof(PurchaseReturnLineRow.SourceLineLabel), Caption = "Source Line", Width = 100, Visible = true, OptionsColumn = { ReadOnly = true } },
                new GridColumn { FieldName = nameof(PurchaseReturnLineRow.ProductName), Caption = "Product", Width = 270, Visible = true, OptionsColumn = { ReadOnly = true } },
                new GridColumn { FieldName = nameof(PurchaseReturnLineRow.Sku), Caption = "SKU", Width = 110, Visible = true, OptionsColumn = { ReadOnly = true } },
                new GridColumn { FieldName = nameof(PurchaseReturnLineRow.SourceReceivedQuantity), Caption = "Source Received", Width = 120, Visible = true, OptionsColumn = { ReadOnly = true } },
                _quantityColumn,
                _receivedQuantityColumn,
                new GridColumn { FieldName = nameof(PurchaseReturnLineRow.UnitPrice), Caption = "Source Unit Cost", Width = 130, Visible = true, ColumnEdit = moneyEditor, OptionsColumn = { ReadOnly = true }, DisplayFormat = { FormatType = DevExpress.Utils.FormatType.Numeric, FormatString = "c2" } },
                new GridColumn { FieldName = nameof(PurchaseReturnLineRow.EstimatedLineAmount), Caption = "Estimated Cost", Width = 130, Visible = true, OptionsColumn = { ReadOnly = true }, DisplayFormat = { FormatType = DevExpress.Utils.FormatType.Numeric, FormatString = "c2" } }
            });
            _detailsView.CellValueChanged += DetailsView_CellValueChanged;
            _detailsGrid.DataSource = _lines;

            _guidanceLabel = new LabelControl
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Padding = new Padding(8, 0, 8, 0),
                Text = "Choose a purchase to see each received purchase line. The source line is retained even when a product appears more than once."
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(10)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 220));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.Controls.Add(headerLayout, 0, 0);
            layout.Controls.Add(_detailsGrid, 0, 1);
            layout.Controls.Add(_guidanceLabel, 0, 2);
            Controls.Add(layout);

            _purchaseLookup.EditValueChanged += PurchaseLookup_EditValueChanged;
            _returnDateEdit.EditValueChanged += (_, _) => UpdateSaveButtonState();
            _reasonEdit.EditValueChanged += (_, _) => UpdateSaveButtonState();
            _notesEdit.EditValueChanged += (_, _) => UpdateSaveButtonState();
            _okButton.DialogResult = DialogResult.None;
            _okButton.Click += OkButton_Click;
            _cancelButton.DialogResult = DialogResult.Cancel;
        }

        protected override bool ValidateForm()
        {
            _detailsView.CloseEditor();
            _detailsView.UpdateCurrentRow();
            if (!_isReady)
            {
                ShowError("Return reference data is still loading. Please wait and try again.");
                return false;
            }
            if (_receiveMode)
            {
                var selectedLines = _lines.Where(line => line.Id > 0).ToList();
                if (selectedLines.Count == 0 || selectedLines.Any(line => line.ReceivedQuantity < 0 || line.ReceivedQuantity > line.Quantity))
                {
                    ShowError("Enter valid cumulative received quantities for the saved return lines.");
                    return false;
                }
                return true;
            }

            if (_purchaseLookup.EditValue == null || _selectedPurchase == null)
            {
                ShowError("Select a source purchase.");
                return false;
            }
            if (_returnDateEdit.EditValue == null || _returnDateEdit.DateTime == DateTime.MinValue)
            {
                ShowError("Select a return date.");
                return false;
            }
            var selected = _lines.Where(line => line.Quantity > 0).ToList();
            if (selected.Count == 0)
            {
                ShowError("Enter a positive return quantity for at least one received purchase line.");
                return false;
            }
            if (selected.Any(line => !line.PurchaseDetailId.HasValue || line.PurchaseDetailId.Value <= 0))
            {
                ShowError("A selected return line cannot be matched to one active source purchase line. Legacy lines with multiple product matches must be resolved before saving.");
                return false;
            }
            if (selected.Any(line => line.Quantity > line.SourceReceivedQuantity))
            {
                ShowError("A return quantity cannot exceed the quantity received on its source purchase line.");
                return false;
            }
            if (selected.GroupBy(line => line.PurchaseDetailId).Any(group => group.Count() > 1))
            {
                ShowError("Use each source purchase line only once on a return.");
                return false;
            }
            return true;
        }

        public override void LoadEntityData(object entity)
        {
            _purchaseReturn = entity as PurchaseReturn
                ?? throw new ArgumentException("Entity must be a PurchaseReturn.", nameof(entity));
            _isNew = _purchaseReturn.Id == 0;
            ApplyHeaderToControls();
            if (_isReady)
            {
                _ = RunAsync(_isNew ? LoadSelectedPurchaseLinesAsync : LoadSavedReturnLinesAsync);
            }
        }

        public override void SaveEntityData(object entity)
        {
            if (_receiveMode) throw new InvalidOperationException("Receipt mode does not edit the purchase-return header.");
            var purchaseReturn = entity as PurchaseReturn
                ?? throw new ArgumentException("Entity must be a PurchaseReturn.", nameof(entity));
            purchaseReturn.ReturnNo = _returnNoEdit.Text.Trim();
            purchaseReturn.PurchaseId = _selectedPurchase?.Id ?? throw new InvalidOperationException("A source purchase must be selected.");
            purchaseReturn.SupplierId = _selectedPurchase.SupplierId;
            purchaseReturn.ReturnDate = _returnDateEdit.DateTime;
            purchaseReturn.TotalAmount = _lines.Where(line => line.Quantity > 0).Sum(line => line.EstimatedLineAmount);
            purchaseReturn.Reason = string.IsNullOrWhiteSpace(_reasonEdit.Text) ? null : _reasonEdit.Text.Trim();
            purchaseReturn.Notes = string.IsNullOrWhiteSpace(_notesEdit.Text) ? null : _notesEdit.Text.Trim();
            if (_isNew) purchaseReturn.Status = "Active";
        }

        public IReadOnlyList<PurchaseReturnDetail> GetReturnDetails()
        {
            _detailsView.CloseEditor();
            _detailsView.UpdateCurrentRow();
            return _lines.Where(line => line.Quantity > 0).Select(line => new PurchaseReturnDetail
            {
                Id = line.Id,
                PurchaseReturnId = _purchaseReturn.Id,
                PurchaseDetailId = line.PurchaseDetailId,
                ProductId = line.ProductId,
                Quantity = line.Quantity,
                ReceivedQuantity = line.ReceivedQuantity,
                UnitPrice = line.UnitPrice,
                LineTotal = line.EstimatedLineAmount,
                Notes = line.Notes
            }).ToList();
        }

        private async Task LoadReferenceDataAsync(CancellationToken cancellationToken)
        {
            var purchasesTask = _purchaseService.GetAllAsync(cancellationToken);
            var suppliersTask = _supplierService.GetAllAsync(cancellationToken);
            var productsTask = _productService.GetAllAsync(cancellationToken);
            await Task.WhenAll(purchasesTask, suppliersTask, productsTask);
            cancellationToken.ThrowIfCancellationRequested();

            _purchases = (await purchasesTask).ToList();
            _purchaseLookup.Properties.DataSource = _purchases;
            _suppliersById.Clear();
            foreach (var supplier in await suppliersTask) _suppliersById[supplier.Id] = supplier;
            _productsById.Clear();
            foreach (var product in await productsTask) _productsById[product.Id] = product;

            _isReady = true;
            ApplyHeaderToControls();
            if (_purchaseReturn.Id > 0 || _receiveMode)
            {
                await LoadSavedReturnLinesAsync(cancellationToken);
            }
            else if (_selectedPurchase != null)
            {
                await LoadSelectedPurchaseLinesAsync(cancellationToken);
            }
            UpdateSaveButtonState();
        }

        private async Task LoadSelectedPurchaseLinesAsync(CancellationToken cancellationToken)
        {
            if (_selectedPurchase == null)
            {
                _lines.Clear();
                _estimatedAmountEdit.Value = 0m;
                UpdateSaveButtonState();
                return;
            }
            var details = await _purchaseService.GetPurchaseDetailsAsync(_selectedPurchase.Id, cancellationToken);
            var detailList = details.Where(detail => !detail.IsDeleted).OrderBy(detail => detail.Id).ToList();

            _isLoading = true;
            _lines.Clear();
            for (var index = 0; index < detailList.Count; index++)
            {
                var detail = detailList[index];
                if (detail.ReceivedQuantity <= 0) continue;
                _productsById.TryGetValue(detail.ProductId, out var product);
                _lines.Add(new PurchaseReturnLineRow
                {
                    PurchaseDetailId = detail.Id,
                    SourceLineLabel = $"#{index + 1}",
                    ProductId = detail.ProductId,
                    ProductName = product?.Name ?? $"Product #{detail.ProductId}",
                    Sku = product?.Sku ?? string.Empty,
                    SourceReceivedQuantity = detail.ReceivedQuantity,
                    UnitPrice = detail.UnitPrice
                });
            }
            _isLoading = false;
            UpdateEstimatedAmount();
            UpdateSaveButtonState();
        }

        private async Task LoadSavedReturnLinesAsync(CancellationToken cancellationToken)
        {
            if (_purchaseReturn.Id <= 0)
            {
                await LoadSelectedPurchaseLinesAsync(cancellationToken);
                return;
            }
            var savedDetails = await _purchaseReturnService.GetPurchaseReturnDetailsAsync(_purchaseReturn.Id, cancellationToken);
            _selectedPurchase = _purchases.FirstOrDefault(purchase => purchase.Id == _purchaseReturn.PurchaseId);
            if (_selectedPurchase != null)
            {
                _purchaseLookup.EditValue = _selectedPurchase.Id;
            }
            IReadOnlyList<PurchaseDetail> sourceDetails = _selectedPurchase == null
                ? Array.Empty<PurchaseDetail>()
                : await _purchaseService.GetPurchaseDetailsAsync(_selectedPurchase.Id, cancellationToken);
            var activeSourceDetails = sourceDetails.Where(detail => !detail.IsDeleted).OrderBy(detail => detail.Id).ToList();
            var sourceById = activeSourceDetails.ToDictionary(detail => detail.Id);
            var sourceByProduct = activeSourceDetails
                .GroupBy(detail => detail.ProductId)
                .ToDictionary(group => group.Key, group => group.ToList());
            var sourceLineNumbers = activeSourceDetails
                .Select((source, index) => (source.Id, Number: index + 1))
                .ToDictionary(item => item.Id, item => item.Number);

            _isLoading = true;
            _lines.Clear();
            foreach (var detail in savedDetails)
            {
                _productsById.TryGetValue(detail.ProductId, out var product);
                var source = FindSourceLine(detail, sourceById, sourceByProduct);
                var sourceLineLabel = source != null && sourceLineNumbers.TryGetValue(source.Id, out var sourceLineNumber)
                    ? $"#{sourceLineNumber}"
                    : "Unmatched";
                _lines.Add(new PurchaseReturnLineRow
                {
                    Id = detail.Id,
                    PurchaseDetailId = source?.Id,
                    SourceLineLabel = sourceLineLabel,
                    ProductId = detail.ProductId,
                    ProductName = product?.Name ?? $"Product #{detail.ProductId}",
                    Sku = product?.Sku ?? string.Empty,
                    SourceReceivedQuantity = source?.ReceivedQuantity ?? 0,
                    Quantity = detail.Quantity,
                    ReceivedQuantity = detail.ReceivedQuantity,
                    UnitPrice = detail.UnitPrice,
                    Notes = detail.Notes
                });
            }
            _isLoading = false;
            _allowLineChanges = !_receiveMode
                && string.Equals(_purchaseReturn.Status, "Active", StringComparison.OrdinalIgnoreCase)
                && _lines.All(line => line.ReceivedQuantity == 0);
            _quantityColumn.OptionsColumn.ReadOnly = !_allowLineChanges || _receiveMode;
            _receivedQuantityColumn.Visible = _receiveMode;
            _receivedQuantityColumn.OptionsColumn.ReadOnly = !_receiveMode;
            _detailsView.OptionsBehavior.ReadOnly = !_allowLineChanges && !_receiveMode;
            _purchaseLookup.Enabled = _isNew && !_receiveMode;
            _returnDateEdit.Enabled = _isNew || _allowLineChanges;
            _reasonEdit.Enabled = _isNew || _allowLineChanges;
            _notesEdit.Enabled = _isNew || _allowLineChanges;
            _statusLabel.Text = $"Status: {_purchaseReturn.Status}";
            if (!_receiveMode && !_allowLineChanges)
            {
                _guidanceLabel.Text = "Saved return lines are locked because the return is not Active or receipt has begun. Header notes/reason remain editable where applicable.";
            }
            if (_receiveMode)
            {
                _quantityColumn.Visible = false;
                _receivedQuantityColumn.Visible = true;
            }
            UpdateEstimatedAmount();
            UpdateSaveButtonState();
        }

        private static PurchaseDetail? FindSourceLine(
            PurchaseReturnDetail returnDetail,
            IReadOnlyDictionary<int, PurchaseDetail> sourceLinesById,
            IReadOnlyDictionary<int, List<PurchaseDetail>> sourceLinesByProduct)
        {
            if (returnDetail.PurchaseDetailId is int sourceLineId)
            {
                return sourceLinesById.TryGetValue(sourceLineId, out var exactSource)
                    && exactSource.ProductId == returnDetail.ProductId
                    ? exactSource
                    : null;
            }

            return sourceLinesByProduct.TryGetValue(returnDetail.ProductId, out var matchingLines)
                && matchingLines.Count == 1
                    ? matchingLines[0]
                    : null;
        }

        private void PurchaseLookup_EditValueChanged(object? sender, EventArgs e)
        {
            if (_isLoading || !_isReady || _receiveMode || !_isNew) return;
            var purchaseId = _purchaseLookup.EditValue == null ? 0 : Convert.ToInt32(_purchaseLookup.EditValue);
            _selectedPurchase = _purchases.FirstOrDefault(purchase => purchase.Id == purchaseId);
            ApplySupplierFromPurchase();
            _ = RunAsync(LoadSelectedPurchaseLinesAsync);
        }

        private void ApplyHeaderToControls()
        {
            _returnNoEdit.Text = _purchaseReturn.ReturnNo;
            _returnDateEdit.EditValue = _purchaseReturn.ReturnDate == DateTime.MinValue
                ? DateTime.Today
                : _purchaseReturn.ReturnDate;
            _reasonEdit.Text = _purchaseReturn.Reason ?? string.Empty;
            _notesEdit.Text = _purchaseReturn.Notes ?? string.Empty;
            _statusLabel.Text = $"Status: {(_purchaseReturn.Id == 0 ? "Active" : _purchaseReturn.Status)}";
            Text = _isNew ? "New Purchase Return" : $"Edit Purchase Return - {_purchaseReturn.ReturnNo}";
            if (_purchaseReturn.PurchaseId > 0)
            {
                _selectedPurchase = _purchases.FirstOrDefault(purchase => purchase.Id == _purchaseReturn.PurchaseId)
                    ?? _selectedPurchase;
                _purchaseLookup.EditValue = _purchaseReturn.PurchaseId;
            }
            ApplySupplierFromPurchase();
        }

        private void ApplySupplierFromPurchase()
        {
            if (_selectedPurchase == null)
            {
                _supplierEdit.Text = string.Empty;
                return;
            }
            _supplierEdit.Text = _suppliersById.TryGetValue(_selectedPurchase.SupplierId, out var supplier)
                ? supplier.Name
                : $"Supplier #{_selectedPurchase.SupplierId}";
        }

        private void DetailsView_CellValueChanged(object? sender, DevExpress.XtraGrid.Views.Base.CellValueChangedEventArgs e)
        {
            if (_isLoading) return;
            UpdateEstimatedAmount();
            UpdateSaveButtonState();
        }

        private void UpdateEstimatedAmount()
        {
            _estimatedAmountEdit.Value = _lines.Where(line => line.Quantity > 0).Sum(line => line.EstimatedLineAmount);
            _detailsView?.RefreshData();
        }

        private void UpdateSaveButtonState()
        {
            if (_okButton == null) return;
            if (_receiveMode)
            {
                _okButton.Enabled = _isReady
                    && _lines.Count > 0
                    && _lines.All(line => line.Id > 0 && line.ReceivedQuantity >= 0 && line.ReceivedQuantity <= line.Quantity);
                return;
            }
            _okButton.Enabled = _isReady
                && (_isNew || _allowLineChanges)
                && _selectedPurchase != null
                && _returnDateEdit.EditValue != null
                && _lines.Any(line => line.Quantity > 0)
                && _lines.Where(line => line.Quantity > 0).All(line =>
                    line.Quantity <= line.SourceReceivedQuantity
                    && line.PurchaseDetailId.HasValue
                    && line.PurchaseDetailId.Value > 0);
        }

        private async void OkButton_Click(object? sender, EventArgs e)
        {
            if (!ValidateForm()) return;
            if (!_receiveMode)
            {
                DialogResult = DialogResult.OK;
                return;
            }

            var quantities = _lines
                .Where(line => line.Id > 0)
                .Select(line => (detailId: line.Id, receivedQuantity: line.ReceivedQuantity))
                .ToList();
            await RunAsync(async cancellationToken =>
            {
                await _purchaseReturnService.ReceivePurchaseReturnAsync(_purchaseReturn.Id, quantities, cancellationToken);
                Updated = true;
                DialogResult = DialogResult.OK;
            });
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

        private sealed class PurchaseReturnLineRow
        {
            public int Id { get; set; }
            public int? PurchaseDetailId { get; set; }
            public string SourceLineLabel { get; set; } = string.Empty;
            public int ProductId { get; set; }
            public string ProductName { get; set; } = string.Empty;
            public string Sku { get; set; } = string.Empty;
            public int SourceReceivedQuantity { get; set; }
            public int Quantity { get; set; }
            public int ReceivedQuantity { get; set; }
            public decimal UnitPrice { get; set; }
            public decimal EstimatedLineAmount => Quantity * UnitPrice;
            public string? Notes { get; set; }
        }
    }
}
