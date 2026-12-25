using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public partial class PurchaseReturnEditForm : EditFormBase
    {
        private readonly IPurchaseService? _purchaseService;
        private readonly ISupplierService? _supplierService;

        private PurchaseReturn _purchaseReturn = null!;
        private bool _isNew = true;

        private NativeTextEdit _returnNoEdit = null!;
        private NativeLookUpEdit _purchaseLookup = null!;
        private NativeLookUpEdit _supplierLookup = null!;
        private NativeDateEdit _returnDateEdit = null!;
        private NativeSpinEdit _totalAmountEdit = null!;
        private NativeMemoEdit _reasonEdit = null!;
        private NativeComboBoxEdit _statusCombo = null!;

        // Single public constructor (multiple service constructors are
        // ambiguous for DI ValidateOnBuild). Resolved from DI by
        // PurchaseReturnsListPage; services populate the
        // Original Purchase / Supplier lookups (previously left empty, so
        // neither required field could ever be selected).
        public PurchaseReturnEditForm(IPurchaseService purchaseService, ISupplierService supplierService)
            : this(new PurchaseReturn(), purchaseService, supplierService) { }

        private PurchaseReturnEditForm(
            PurchaseReturn purchaseReturn,
            IPurchaseService? purchaseService,
            ISupplierService? supplierService)
        {
            _purchaseReturn = purchaseReturn ?? new PurchaseReturn();
            _purchaseService = purchaseService;
            _supplierService = supplierService;
            _isNew = _purchaseReturn.Id == 0;

            InitializeComponent();
            LoadEntityData(_purchaseReturn);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _ = RunAsync(PopulateLookupsAsync);
        }

        private async Task PopulateLookupsAsync(CancellationToken cancellationToken)
        {
            if (_purchaseService != null)
            {
                var selected = _purchaseLookup.EditValue;
                var purchases = await _purchaseService.GetAllAsync(cancellationToken);
                _purchaseLookup.Properties.DataSource = purchases
                    .OrderByDescending(p => p.PurchaseDate).ToList();
                if (selected != null) _purchaseLookup.EditValue = selected;
            }

            if (_supplierService != null)
            {
                var selected = _supplierLookup.EditValue;
                var suppliers = await _supplierService.GetAllAsync(cancellationToken);
                _supplierLookup.Properties.DataSource = suppliers.OrderBy(s => s.Name).ToList();
                if (selected != null) _supplierLookup.EditValue = selected;
            }

            ValidateForm();
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Purchase Return" : "Edit Purchase Return";
            Size = new Size(600, 550);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 10,
                Padding = new Padding(20)
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 9; i++)
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Return No
            mainLayout.Controls.Add(CreateLabel("Return # *:"), 0, 0);
            _returnNoEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            _returnNoEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_returnNoEdit, 1, 0);

            // Original Purchase
            mainLayout.Controls.Add(CreateLabel("Original Purchase *:"), 0, 1);
            _purchaseLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "InvoiceNo",
                    ValueMember = "Id",
                    NullText = "Select purchase...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = NativeBestFitMode.BestFitResizePopup,
                    SearchMode = NativeSearchMode.AutoFilter
                }
            };
            _purchaseLookup.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_purchaseLookup, 1, 1);

            // Supplier
            mainLayout.Controls.Add(CreateLabel("Supplier *:"), 0, 2);
            _supplierLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select supplier...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = NativeBestFitMode.BestFitResizePopup,
                    SearchMode = NativeSearchMode.AutoFilter
                }
            };
            _supplierLookup.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_supplierLookup, 1, 2);

            // Return Date
            mainLayout.Controls.Add(CreateLabel("Return Date *:"), 0, 3);
            _returnDateEdit = new NativeDateEdit
            {
                Dock = DockStyle.Fill,
                EditValue = DateTime.Today,
                Properties =
                {
                    AutoHeight = false,
                    CalendarView = NativeCalendarView.Classic
                }
            };
            _returnDateEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_returnDateEdit, 1, 3);

            // Total Amount
            mainLayout.Controls.Add(CreateLabel("Total Amount *:"), 0, 4);
            _totalAmountEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { AutoHeight = false, MinValue = 0, MaxValue = 999999999, IsFloatValue = true, Increment = 0.01m }
            };
            mainLayout.Controls.Add(_totalAmountEdit, 1, 4);

            // Reason
            mainLayout.Controls.Add(CreateLabel("Reason *:"), 0, 5);
            _reasonEdit = new NativeMemoEdit { Dock = DockStyle.Fill, Properties = { AutoHeight = false, MaxLength = 500 } };
            mainLayout.Controls.Add(_reasonEdit, 1, 5);

            // Status
            mainLayout.Controls.Add(CreateLabel("Status:"), 0, 6);
            _statusCombo = new NativeComboBoxEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    AutoHeight = false,
                    TextEditStyle = NativeTextEditStyle.DisableTextEditor,
                    Items = { "Active", "Cancelled" }
                }
            };
            _statusCombo.SelectedIndex = 0;
            mainLayout.Controls.Add(_statusCombo, 1, 6);

            // Notes
            mainLayout.Controls.Add(CreateLabel("Notes:"), 0, 7);
            var notesEdit = new NativeMemoEdit { Dock = DockStyle.Fill, Properties = { AutoHeight = false, MaxLength = 500 } };
            mainLayout.Controls.Add(notesEdit, 1, 7);

            ContentPanel.Controls.Add(mainLayout);

            _okButton.Enabled = _isNew;
            _okButton.Click += (s, e) => { if (ValidateForm()) DialogResult = DialogResult.OK; };
            _cancelButton.Click += (s, e) => DialogResult = DialogResult.Cancel;
        }

        protected override bool ValidateForm()
        {
            bool isValid = true;

            if (string.IsNullOrWhiteSpace(_returnNoEdit.Text))
                isValid = false;

            if (_purchaseLookup?.EditValue == null)
                isValid = false;

            if (_supplierLookup?.EditValue == null)
                isValid = false;

            if (_returnDateEdit?.EditValue == null)
                isValid = false;

            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var pr = (PurchaseReturn)entity;
            _purchaseReturn = pr;
            _returnNoEdit.Text = pr.ReturnNo;

            // Set unconditionally: the lookup keeps the value pending until
            // PopulateLookupsAsync assigns its data source on show.
            if (pr.PurchaseId > 0)
                _purchaseLookup.EditValue = pr.PurchaseId;

            if (pr.SupplierId > 0)
                _supplierLookup.EditValue = pr.SupplierId;

            _returnDateEdit.EditValue = pr.ReturnDate;
            _totalAmountEdit.Value = pr.TotalAmount;
            _reasonEdit.Text = pr.Reason ?? string.Empty;
            _statusCombo.Text = pr.Status;

            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            var pr = (PurchaseReturn)entity;
            pr.ReturnNo = _returnNoEdit.Text.Trim();
            pr.PurchaseId = Convert.ToInt32(_purchaseLookup.EditValue);
            pr.SupplierId = Convert.ToInt32(_supplierLookup.EditValue);
            pr.ReturnDate = _returnDateEdit.DateTime;
            pr.TotalAmount = _totalAmountEdit.Value;
            pr.Reason = string.IsNullOrWhiteSpace(_reasonEdit.Text) ? null : _reasonEdit.Text.Trim();
            pr.Status = _statusCombo.Text;
        }

        private NativeLabel CreateLabel(string text)
        {
            return new NativeLabel
            {
                Text = text,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } },
                Padding = new Padding(0, 0, 10, 0)
            };
        }
    }
}
