using System;
using System.Drawing;
using System.Windows.Forms;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Edit form for Starman stock transfer received/accept records.
    /// </summary>
    public partial class StarStockTransferReceivedEditForm : EditFormBase
    {
        private StarStockTransferReceived _transfer = null!;
        private bool _isNew = true;

        private NativeTextEdit _transferNoEdit = null!;
        private NativeSpinEdit _fromLocationEdit = null!;
        private NativeSpinEdit _toLocationEdit = null!;
        private NativeDateEdit _transferDateEdit = null!;
        private NativeComboBoxEdit _statusEdit = null!;
        private NativeMemoEdit _notesEdit = null!;

        public StarStockTransferReceivedEditForm() : this(new StarStockTransferReceived()) { }

        public StarStockTransferReceivedEditForm(StarStockTransferReceived transfer)
        {
            _transfer = transfer ?? new StarStockTransferReceived();
            _isNew = _transfer.Id == 0;

            InitializeComponent();
            LoadEntityData(_transfer);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Stock Transfer (Received)" : "Edit Stock Transfer (Received)";
            Size = new Size(520, 440);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 7,
                Padding = new Padding(16)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 6; i++)
            {
                float rowHeight = i == 5 ? 80f : 40f;
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeight));
            }
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            layout.Controls.Add(CreateLabel("Transfer No *:"), 0, 0);
            _transferNoEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            _transferNoEdit.EditValueChanged += (s, e) => ValidateForm();
            layout.Controls.Add(_transferNoEdit, 1, 0);

            layout.Controls.Add(CreateLabel("From Location *:"), 0, 1);
            _fromLocationEdit = new NativeSpinEdit { Dock = DockStyle.Fill, Properties = { MinValue = 1, MaxValue = 999999 } };
            _fromLocationEdit.EditValueChanged += (s, e) => ValidateForm();
            layout.Controls.Add(_fromLocationEdit, 1, 1);

            layout.Controls.Add(CreateLabel("To Location *:"), 0, 2);
            _toLocationEdit = new NativeSpinEdit { Dock = DockStyle.Fill, Properties = { MinValue = 1, MaxValue = 999999 } };
            _toLocationEdit.EditValueChanged += (s, e) => ValidateForm();
            layout.Controls.Add(_toLocationEdit, 1, 2);

            layout.Controls.Add(CreateLabel("Transfer Date:"), 0, 3);
            _transferDateEdit = new NativeDateEdit
            {
                Dock = DockStyle.Fill,
                Properties = { DisplayFormat = { FormatString = "yyyy-MM-dd", FormatType = NativeFormatType.DateTime } }
            };
            layout.Controls.Add(_transferDateEdit, 1, 3);

            layout.Controls.Add(CreateLabel("Status *:"), 0, 4);
            _statusEdit = CreateComboBox(new[] { "Pending", "Accepted", "Rejected" });
            layout.Controls.Add(_statusEdit, 1, 4);

            layout.Controls.Add(CreateLabel("Notes:"), 0, 5);
            _notesEdit = new NativeMemoEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            layout.Controls.Add(_notesEdit, 1, 5);

            ContentPanel.Controls.Add(layout);
        }

        private NativeComboBoxEdit CreateComboBox(string[] items)
        {
            var combo = new NativeComboBoxEdit { Dock = DockStyle.Fill };
            combo.Properties.Items.AddRange(items);
            return combo;
        }

        protected override bool ValidateForm()
        {
            var isValid = !string.IsNullOrWhiteSpace(_transferNoEdit.Text)
                          && _fromLocationEdit.Value > 0
                          && _toLocationEdit.Value > 0;

            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var t = (StarStockTransferReceived)entity;
            _transferNoEdit.Text = t.TransferNo;
            _fromLocationEdit.Value = t.FromLocationId;
            _toLocationEdit.Value = t.ToLocationId;
            _transferDateEdit.EditValue = t.TransferDate == default ? DateTime.Today : t.TransferDate;
            _statusEdit.Text = string.IsNullOrEmpty(t.Status) ? "Pending" : t.Status;
            _notesEdit.Text = t.Notes ?? string.Empty;

            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            var t = (StarStockTransferReceived)entity;
            t.TransferNo = _transferNoEdit.Text.Trim();
            t.FromLocationId = (int)_fromLocationEdit.Value;
            t.ToLocationId = (int)_toLocationEdit.Value;
            t.TransferDate = _transferDateEdit.EditValue is DateTime d ? d : DateTime.Today;
            t.Status = _statusEdit.Text;
            t.Notes = string.IsNullOrWhiteSpace(_notesEdit.Text) ? string.Empty : _notesEdit.Text.Trim();
        }

        private NativeLabel CreateLabel(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } },
            Padding = new Padding(0, 0, 10, 0)
        };
    }
}
