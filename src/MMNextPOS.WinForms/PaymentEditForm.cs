using System;
using System.Drawing;
using System.Windows.Forms;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public partial class PaymentEditForm : EditFormBase
    {
        private Payment _payment = null!;
        private bool _isNew = true;

        private NativeTextEdit _paymentNoEdit = null!;
        private NativeLookUpEdit _paymentTypeLookup = null!;
        private NativeDateEdit _paymentDateEdit = null!;
        private NativeLookUpEdit _methodLookup = null!;
        private NativeSpinEdit _amountEdit = null!;
        private NativeTextEdit _referenceNoEdit = null!;
        private NativeTextEdit _bankNameEdit = null!;
        private NativeTextEdit _chequeNoEdit = null!;
        private NativeDateEdit _chequeDateEdit = null!;
        private NativeLookUpEdit _saleLookup = null!;
        private NativeLookUpEdit _purchaseLookup = null!;
        private NativeLookUpEdit _customerLookup = null!;
        private NativeLookUpEdit _supplierLookup = null!;
        private NativeMemoEdit _notesEdit = null!;
        private NativeComboBoxEdit _statusCombo = null!;

        public PaymentEditForm() : this(new Payment()) { }

        public PaymentEditForm(Payment payment)
        {
            _payment = payment ?? new Payment();
            _isNew = _payment.Id == 0;

            InitializeComponent();
            LoadEntityData(_payment);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Payment" : "Edit Payment";
            Size = new Size(700, 600);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 14,
                Padding = new Padding(20)
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 13; i++)
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Payment No
            mainLayout.Controls.Add(CreateLabel("Payment # *:"), 0, 0);
            _paymentNoEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            _paymentNoEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_paymentNoEdit, 1, 0);

            // Payment Type (Customer / Supplier)
            mainLayout.Controls.Add(CreateLabel("Payment Type *:"), 0, 1);
            _paymentTypeLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Value",
                    ValueMember = "Key",
                    NullText = "Select payment type...",
                    DataSource = new List<object>
                    {
                        new { Key = "Customer", Value = "Customer" },
                        new { Key = "Supplier", Value = "Supplier" }
                    }
                }
            };
            mainLayout.Controls.Add(_paymentTypeLookup, 1, 1);

            // Date
            mainLayout.Controls.Add(CreateLabel("Date *:"), 0, 2);
            _paymentDateEdit = new NativeDateEdit
            {
                Dock = DockStyle.Fill,
                EditValue = DateTime.Today,
                Properties =
                {
                    AutoHeight = false,
                    CalendarView = NativeCalendarView.Classic
                }
            };
            mainLayout.Controls.Add(_paymentDateEdit, 1, 2);

            // Method
            mainLayout.Controls.Add(CreateLabel("Method *:"), 0, 3);
            _methodLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Value",
                    ValueMember = "Key",
                    NullText = "Select method...",
                    DataSource = new List<object>
                    {
                        new { Key = "Cash", Value = "Cash" },
                        new { Key = "Bank", Value = "Bank" },
                        new { Key = "Cheque", Value = "Cheque" },
                        new { Key = "Card", Value = "Card" },
                        new { Key = "Mobile", Value = "Mobile" }
                    }
                }
            };
            mainLayout.Controls.Add(_methodLookup, 1, 3);

            // Amount
            mainLayout.Controls.Add(CreateLabel("Amount *:"), 0, 4);
            _amountEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { AutoHeight = false, MinValue = 0, MaxValue = 999999999, IsFloatValue = true, Increment = 0.01m }
            };
            mainLayout.Controls.Add(_amountEdit, 1, 4);

            // Reference No
            mainLayout.Controls.Add(CreateLabel("Reference #:"), 0, 5);
            _referenceNoEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            mainLayout.Controls.Add(_referenceNoEdit, 1, 5);

            // Bank Name
            mainLayout.Controls.Add(CreateLabel("Bank Name:"), 0, 6);
            _bankNameEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            mainLayout.Controls.Add(_bankNameEdit, 1, 6);

            // Cheque No
            mainLayout.Controls.Add(CreateLabel("Cheque #:"), 0, 7);
            _chequeNoEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            mainLayout.Controls.Add(_chequeNoEdit, 1, 7);

            // Cheque Date
            mainLayout.Controls.Add(CreateLabel("Cheque Date:"), 0, 8);
            _chequeDateEdit = new NativeDateEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    AutoHeight = false,
                    CalendarView = NativeCalendarView.Classic
                }
            };
            mainLayout.Controls.Add(_chequeDateEdit, 1, 8);

            // Linked Sale
            mainLayout.Controls.Add(CreateLabel("Linked Sale:"), 0, 9);
            _saleLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "InvoiceNo",
                    ValueMember = "Id",
                    NullText = "Select sale...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = NativeBestFitMode.BestFitResizePopup,
                    SearchMode = NativeSearchMode.AutoFilter
                }
            };
            mainLayout.Controls.Add(_saleLookup, 1, 9);

            // Linked Purchase
            mainLayout.Controls.Add(CreateLabel("Linked Purchase:"), 0, 10);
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
            mainLayout.Controls.Add(_purchaseLookup, 1, 10);

            // Customer
            mainLayout.Controls.Add(CreateLabel("Customer:"), 0, 11);
            _customerLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select customer...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = NativeBestFitMode.BestFitResizePopup,
                    SearchMode = NativeSearchMode.AutoFilter
                }
            };
            mainLayout.Controls.Add(_customerLookup, 1, 11);

            // Supplier
            mainLayout.Controls.Add(CreateLabel("Supplier:"), 0, 12);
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
            mainLayout.Controls.Add(_supplierLookup, 1, 12);

            // Notes
            mainLayout.Controls.Add(CreateLabel("Notes:"), 0, 13);
            _notesEdit = new NativeMemoEdit
            {
                Dock = DockStyle.Fill,
                Properties = { AutoHeight = false, MaxLength = 500 }
            };
            mainLayout.Controls.Add(_notesEdit, 1, 13);

            // Status
            mainLayout.Controls.Add(CreateLabel("Status:"), 0, 14);
            _statusCombo = new NativeComboBoxEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    Items = { "Cleared", "Pending", "Bounced", "Cancelled" },
                    TextEditStyle = NativeTextEditStyle.DisableTextEditor
                }
            };
            mainLayout.Controls.Add(_statusCombo, 1, 14);

            Controls.Add(mainLayout);

            _okButton.Enabled = _isNew;
            _okButton.Click += (s, e) => { if (ValidateForm()) DialogResult = DialogResult.OK; };
            _cancelButton.Click += (s, e) => DialogResult = DialogResult.Cancel;
        }

        protected override bool ValidateForm()
        {
            bool isValid = true;

            if (string.IsNullOrWhiteSpace(_paymentNoEdit.Text))
                isValid = false;

            if (_paymentTypeLookup.EditValue == null)
                isValid = false;

            if (_paymentDateEdit.EditValue == null)
                isValid = false;

            if (_methodLookup.EditValue == null)
                isValid = false;

            if (_amountEdit.Value <= 0m)
                isValid = false;

            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var payment = (Payment)entity;
            _paymentNoEdit.Text = payment.PaymentNo;

            // Set payment type based on whether customer or supplier is selected
            if (payment.SupplierId > 0)
                _paymentTypeLookup.EditValue = "Supplier";
            else if (payment.CustomerId > 0)
                _paymentTypeLookup.EditValue = "Customer";

            _paymentDateEdit.EditValue = payment.PaymentDate;
            _methodLookup.EditValue = payment.Method;
            _amountEdit.Value = payment.Amount;
            _referenceNoEdit.Text = payment.ReferenceNo ?? string.Empty;
            _bankNameEdit.Text = payment.BankName ?? string.Empty;
            _chequeNoEdit.Text = payment.ChequeNo ?? string.Empty;

            if (payment.ChequeDate.HasValue)
                _chequeDateEdit.EditValue = payment.ChequeDate.Value;

            if (payment.SaleId.HasValue)
                _saleLookup.EditValue = payment.SaleId.Value;
            else if (payment.PurchaseId.HasValue)
                _purchaseLookup.EditValue = payment.PurchaseId.Value;
            else if (payment.CustomerId > 0)
                _customerLookup.EditValue = payment.CustomerId.Value;
            else if (payment.SupplierId > 0)
                _supplierLookup.EditValue = payment.SupplierId.Value;

            _notesEdit.Text = string.IsNullOrWhiteSpace(payment.Notes) ? null : payment.Notes.Trim();
            _statusCombo.EditValue = payment.Status ?? "Cleared";

            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            var payment = (Payment)entity;
            payment.PaymentNo = _paymentNoEdit.Text.Trim();
            var paymentType = _paymentTypeLookup.EditValue?.ToString();
            // Determine supplier/customer based on payment type
            if (paymentType == "Supplier")
            {
                payment.SupplierId = _supplierLookup.EditValue == null ? 0 : Convert.ToInt32(_supplierLookup.EditValue);
                payment.CustomerId = null;
            }
            else
            {
                payment.CustomerId = _customerLookup.EditValue == null ? 0 : Convert.ToInt32(_customerLookup.EditValue);
                payment.SupplierId = null;
            }
            payment.PaymentDate = _paymentDateEdit.DateTime;
            payment.Method = _methodLookup.EditValue?.ToString() ?? "Cash";
            payment.Amount = _amountEdit.Value;
            payment.ReferenceNo = _referenceNoEdit.Text.Trim();
            payment.BankName = _bankNameEdit.Text.Trim();
            payment.ChequeNo = _chequeNoEdit.Text.Trim();
            payment.ChequeDate = _chequeDateEdit.DateTime;
            payment.Notes = string.IsNullOrWhiteSpace(_notesEdit.Text) ? null : _notesEdit.Text.Trim();
            payment.Status = _statusCombo.EditValue?.ToString() ?? "Cleared";

            // Clear linked entities not selected
            if (paymentType == "Supplier")
            {
                payment.PurchaseId = _purchaseLookup.EditValue == null ? (int?)null : Convert.ToInt32(_purchaseLookup.EditValue);
                payment.SaleId = null;
                payment.CustomerId = null;
            }
            else
            {
                payment.SaleId = _saleLookup.EditValue == null ? (int?)null : Convert.ToInt32(_saleLookup.EditValue);
                payment.PurchaseId = null;
                payment.SupplierId = null;
            }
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
