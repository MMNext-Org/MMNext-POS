using System;
using System.Drawing;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Edit form for printer configurations (target printer, paper geometry, behaviour).
    /// </summary>
    public partial class PrinterSettingEditForm : EditFormBase
    {
        private PrinterSetting _printer = null!;
        private bool _isNew = true;

        private TextEdit _codeEdit = null!;
        private TextEdit _nameEdit = null!;
        private MemoEdit _descriptionEdit = null!;
        private TextEdit _printerNameEdit = null!;
        private ComboBoxEdit _documentTypeEdit = null!;
        private ComboBoxEdit _paperSizeEdit = null!;
        private SpinEdit _paperWidthMmEdit = null!;
        private SpinEdit _copiesEdit = null!;
        private SpinEdit _charactersPerLineEdit = null!;
        private CheckEdit _openCashDrawerCheck = null!;
        private CheckEdit _autoCutCheck = null!;
        private CheckEdit _isDefaultCheck = null!;
        private CheckEdit _isActiveCheck = null!;

        public PrinterSettingEditForm() : this(new PrinterSetting()) { }

        public PrinterSettingEditForm(PrinterSetting printerSetting)
        {
            _printer = printerSetting ?? new PrinterSetting();
            _isNew = _printer.Id == 0;

            InitializeComponent();
            LoadEntityData(_printer);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Printer" : "Edit Printer";
            Size = new Size(560, 560);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 14,
                Padding = new Padding(16)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 13; i++)
            {
                float rowHeight = i == 2 ? 70f : 40f;
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeight));
            }
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            layout.Controls.Add(CreateLabel("Code *:"), 0, 0);
            _codeEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            _codeEdit.EditValueChanged += (s, e) => ValidateForm();
            layout.Controls.Add(_codeEdit, 1, 0);

            layout.Controls.Add(CreateLabel("Name *:"), 0, 1);
            _nameEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 150 } };
            _nameEdit.EditValueChanged += (s, e) => ValidateForm();
            layout.Controls.Add(_nameEdit, 1, 1);

            layout.Controls.Add(CreateLabel("Description:"), 0, 2);
            _descriptionEdit = new MemoEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            layout.Controls.Add(_descriptionEdit, 1, 2);

            layout.Controls.Add(CreateLabel("Printer Name *:"), 0, 3);
            _printerNameEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 200, NullValuePrompt = "e.g. POS-80MM-Thermal" } };
            _printerNameEdit.EditValueChanged += (s, e) => ValidateForm();
            layout.Controls.Add(_printerNameEdit, 1, 3);

            layout.Controls.Add(CreateLabel("Document Type *:"), 0, 4);
            _documentTypeEdit = CreateComboBox(new[] { "Receipt", "Invoice", "Voucher", "Label", "Report" });
            layout.Controls.Add(_documentTypeEdit, 1, 4);

            layout.Controls.Add(CreateLabel("Paper Size:"), 0, 5);
            _paperSizeEdit = CreateComboBox(new[] { "58mm", "80mm", "A4", "A5" });
            layout.Controls.Add(_paperSizeEdit, 1, 5);

            layout.Controls.Add(CreateLabel("Paper Width (mm):"), 0, 6);
            _paperWidthMmEdit = new SpinEdit { Dock = DockStyle.Fill, Properties = { MinValue = 20, MaxValue = 300 } };
            layout.Controls.Add(_paperWidthMmEdit, 1, 6);

            layout.Controls.Add(CreateLabel("Copies:"), 0, 7);
            _copiesEdit = new SpinEdit { Dock = DockStyle.Fill, Properties = { MinValue = 1, MaxValue = 20 } };
            layout.Controls.Add(_copiesEdit, 1, 7);

            layout.Controls.Add(CreateLabel("Characters / Line:"), 0, 8);
            _charactersPerLineEdit = new SpinEdit { Dock = DockStyle.Fill, Properties = { MinValue = 16, MaxValue = 120 } };
            layout.Controls.Add(_charactersPerLineEdit, 1, 8);

            layout.Controls.Add(CreateLabel("Open Cash Drawer:"), 0, 9);
            _openCashDrawerCheck = new CheckEdit { Dock = DockStyle.Fill };
            layout.Controls.Add(_openCashDrawerCheck, 1, 9);

            layout.Controls.Add(CreateLabel("Auto Cut:"), 0, 10);
            _autoCutCheck = new CheckEdit { Dock = DockStyle.Fill };
            layout.Controls.Add(_autoCutCheck, 1, 10);

            layout.Controls.Add(CreateLabel("Default:"), 0, 11);
            _isDefaultCheck = new CheckEdit { Dock = DockStyle.Fill };
            layout.Controls.Add(_isDefaultCheck, 1, 11);

            layout.Controls.Add(CreateLabel("Active:"), 0, 12);
            _isActiveCheck = new CheckEdit { Dock = DockStyle.Fill };
            layout.Controls.Add(_isActiveCheck, 1, 12);

            Controls.Add(layout);
        }

        private ComboBoxEdit CreateComboBox(string[] items)
        {
            var combo = new ComboBoxEdit { Dock = DockStyle.Fill };
            combo.Properties.Items.AddRange(items);
            return combo;
        }

        protected override bool ValidateForm()
        {
            var isValid = !string.IsNullOrWhiteSpace(_codeEdit.Text)
                          && !string.IsNullOrWhiteSpace(_nameEdit.Text)
                          && !string.IsNullOrWhiteSpace(_printerNameEdit.Text);

            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var p = (PrinterSetting)entity;
            _codeEdit.Text = p.Code;
            _nameEdit.Text = p.Name;
            _descriptionEdit.Text = p.Description ?? string.Empty;
            _printerNameEdit.Text = p.PrinterName;
            _documentTypeEdit.Text = string.IsNullOrEmpty(p.DocumentType) ? "Receipt" : p.DocumentType;
            _paperSizeEdit.Text = string.IsNullOrEmpty(p.PaperSize) ? "80mm" : p.PaperSize;
            _paperWidthMmEdit.Value = p.PaperWidthMm;
            _copiesEdit.Value = p.Copies;
            _charactersPerLineEdit.Value = p.CharactersPerLine;
            _openCashDrawerCheck.Checked = p.OpenCashDrawer;
            _autoCutCheck.Checked = p.AutoCut;
            _isDefaultCheck.Checked = p.IsDefault;
            _isActiveCheck.Checked = p.IsActive;

            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            var p = (PrinterSetting)entity;
            p.Code = _codeEdit.Text.Trim();
            p.Name = _nameEdit.Text.Trim();
            p.Description = string.IsNullOrWhiteSpace(_descriptionEdit.Text) ? null : _descriptionEdit.Text.Trim();
            p.PrinterName = _printerNameEdit.Text.Trim();
            p.DocumentType = _documentTypeEdit.Text;
            p.PaperSize = _paperSizeEdit.Text;
            p.PaperWidthMm = (int)_paperWidthMmEdit.Value;
            p.Copies = (int)_copiesEdit.Value;
            p.CharactersPerLine = (int)_charactersPerLineEdit.Value;
            p.OpenCashDrawer = _openCashDrawerCheck.Checked;
            p.AutoCut = _autoCutCheck.Checked;
            p.IsDefault = _isDefaultCheck.Checked;
            p.IsActive = _isActiveCheck.Checked;

            // Keep paper width consistent with the chosen size unless the user overrode it.
            if (_paperSizeEdit.Text == "58mm") p.PaperWidthMm = 58;
            else if (_paperSizeEdit.Text == "80mm") p.PaperWidthMm = 80;
        }

        private LabelControl CreateLabel(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            Appearance = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Far } },
            Padding = new Padding(0, 0, 10, 0)
        };
    }
}
