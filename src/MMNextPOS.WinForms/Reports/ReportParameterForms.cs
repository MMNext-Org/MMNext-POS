using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// Base class for report parameter forms. Native WinForms (formerly
    /// XtraForm + DevExpress editors); the parameter dictionary contract
    /// (DateFrom/DateTo/LocationId/IncludeDetails, EntityCode/EntityId)
    /// is unchanged for ReportsViewerForm.
    /// </summary>
    public abstract class ReportParameterForm : Form
    {
        protected Dictionary<string, object> _parameters = new();
        protected bool _isValid = false;

        private readonly Panel _paramPanel;

        protected ReportParameterForm(string title)
        {
            Text = title;
            Size = new Size(520, 500);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            MinimumSize = new Size(450, 400);
            ShowIcon = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            BackColor = BrandTheme.Cream;
            ForeColor = BrandTheme.Text;
            Font = BrandTheme.BodyFont;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(20)
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _paramPanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(20, 16, 20, 16)
            };
            mainLayout.Controls.Add(_paramPanel, 0, 0);

            var buttonPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 12, 0, 0)
            };
            var okButton = new Button
            {
                Text = "Generate",
                Width = 124,
                Height = 48,
                Margin = new Padding(8, 0, 0, 0),
                Font = new Font(BrandTheme.FontFamily, 10.5F, FontStyle.Bold)
            };
            BrandTheme.StylePrimaryButton(okButton);
            okButton.Click += (s, e) =>
            {
                if (ValidateParameters())
                {
                    _isValid = true;
                    DialogResult = DialogResult.OK;
                    Close();
                }
            };

            var cancelButton = new Button
            {
                Text = "Cancel",
                DialogResult = DialogResult.Cancel,
                Width = 104,
                Height = 48,
                Margin = new Padding(8, 0, 0, 0)
            };
            BrandTheme.StyleGhostButton(cancelButton);

            buttonPanel.Controls.Add(cancelButton);
            buttonPanel.Controls.Add(okButton);
            mainLayout.Controls.Add(buttonPanel, 0, 1);

            Controls.Add(mainLayout);
            AcceptButton = okButton;
            CancelButton = cancelButton;
        }

        /// <summary>Panel derived forms fill with parameter controls.</summary>
        protected Panel ParameterPanel => _paramPanel;

        protected virtual bool ValidateParameters() => true;

        public Dictionary<string, object> GetParameters() => _parameters;

        public bool IsValid => _isValid;

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Derived parameter controls exist by now; give any the form
            // left unstyled the palette defaults.
            BrandTheme.ApplyDefaultControlStyles(this);
            // Plain Form (not AsyncFormBase): localize explicitly.
            FormLocalizer.Localize(this);
        }

        protected static Label CreateLabel(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold),
            ForeColor = BrandTheme.Text,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleRight,
            Padding = new Padding(0, 0, 10, 0)
        };

        protected static TableLayoutPanel CreateLayout(int rows)
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = rows,
                Padding = new Padding(0)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < rows - 1; i++)
            {
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            }

            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            return layout;
        }
    }

    /// <summary>
    /// Parameter form for date range reports.
    /// </summary>
    public class DateRangeParameterForm : ReportParameterForm
    {
        private readonly DateTimePicker _dateFromEdit;
        private readonly DateTimePicker _dateToEdit;
        private readonly ComboBox _locationEdit;
        private readonly CheckBox _includeDetailsCheck;

        public DateRangeParameterForm(string title, string reportName) : base(title)
        {
            var layout = CreateLayout(5);

            layout.Controls.Add(CreateLabel("Date From *:"), 0, 0);
            _dateFromEdit = new DateTimePicker
            {
                Dock = DockStyle.Fill,
                Format = DateTimePickerFormat.Short,
                Value = DateTime.Today.AddDays(-30)
            };
            layout.Controls.Add(_dateFromEdit, 1, 0);

            layout.Controls.Add(CreateLabel("Date To *:"), 0, 1);
            _dateToEdit = new DateTimePicker
            {
                Dock = DockStyle.Fill,
                Format = DateTimePickerFormat.Short,
                Value = DateTime.Today
            };
            layout.Controls.Add(_dateToEdit, 1, 1);

            // Location (optional - populated from service by caller)
            layout.Controls.Add(CreateLabel("Location:"), 0, 2);
            _locationEdit = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _locationEdit.Items.Add("All Locations");
            _locationEdit.SelectedIndex = 0;
            layout.Controls.Add(_locationEdit, 1, 2);

            layout.Controls.Add(CreateLabel("Options:"), 0, 3);
            _includeDetailsCheck = new CheckBox
            {
                Dock = DockStyle.Fill,
                Text = "Include detailed breakdown",
                Checked = true
            };
            layout.Controls.Add(_includeDetailsCheck, 1, 3);

            ParameterPanel.Controls.Add(layout);
        }

        protected override bool ValidateParameters()
        {
            var fromDate = _dateFromEdit.Value.Date;
            var toDate = _dateToEdit.Value.Date;

            if (fromDate > toDate)
            {
                MessageBox.Show(this, FormLocalizer.TranslateMessage("From date cannot be after To date."), FormLocalizer.Translate("Validation Error"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            _parameters["DateFrom"] = fromDate;
            _parameters["DateTo"] = toDate;
            _parameters["LocationId"] = _locationEdit.SelectedValue ?? 0;
            _parameters["IncludeDetails"] = _includeDetailsCheck.Checked;
            return true;
        }
    }

    /// <summary>
    /// Parameter form for single entity reports (e.g., Sale Receipt by SaleId).
    /// </summary>
    public class EntityParameterForm : ReportParameterForm
    {
        private readonly ComboBox _entityLookup;
        private readonly TextBox _entityCodeEdit;
        private readonly RadioButton _byCodeRadio;
        private readonly RadioButton _byLookupRadio;

        public EntityParameterForm(string title, string entityLabel) : base(title)
        {
            var layout = CreateLayout(4);

            layout.Controls.Add(CreateLabel("Select by:"), 0, 0);
            var modePanel = new FlowLayoutPanel { Dock = DockStyle.Fill };
            _byCodeRadio = new RadioButton { Text = "By Code/Number", Checked = true, AutoSize = true };
            _byLookupRadio = new RadioButton { Text = "Select from List", AutoSize = true };
            _byCodeRadio.CheckedChanged += (s, e) => UpdateVisibility();
            modePanel.Controls.Add(_byCodeRadio);
            modePanel.Controls.Add(_byLookupRadio);
            layout.Controls.Add(modePanel, 1, 0);

            layout.Controls.Add(CreateLabel($"{entityLabel} Code:"), 0, 1);
            _entityCodeEdit = new TextBox { Dock = DockStyle.Fill, MaxLength = 50 };
            layout.Controls.Add(_entityCodeEdit, 1, 1);

            // Lookup (populated from service by caller)
            layout.Controls.Add(CreateLabel($"Select {entityLabel}:"), 0, 2);
            _entityLookup = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                DisplayMember = "DisplayText",
                ValueMember = "Id"
            };
            layout.Controls.Add(_entityLookup, 1, 2);

            ParameterPanel.Controls.Add(layout);
            UpdateVisibility();
        }

        private void UpdateVisibility()
        {
            _entityCodeEdit.Visible = _byCodeRadio.Checked;
            _entityLookup.Visible = !_byCodeRadio.Checked;
        }

        protected override bool ValidateParameters()
        {
            if (_byCodeRadio.Checked)
            {
                if (string.IsNullOrWhiteSpace(_entityCodeEdit.Text))
                {
                    MessageBox.Show(this, FormLocalizer.TranslateMessage("Please enter a code/number."), FormLocalizer.Translate("Validation Error"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }

                string code = _entityCodeEdit.Text.Trim();
                _parameters["EntityCode"] = code;
                // ReportsViewerForm populates by EntityId; a numeric code
                // is the id, so supply both (the XtraForm version only set
                // EntityCode and the viewer then failed on EntityId).
                if (int.TryParse(code, out int entityId))
                {
                    _parameters["EntityId"] = entityId;
                }
            }
            else
            {
                if (_entityLookup.SelectedValue == null)
                {
                    MessageBox.Show(this, FormLocalizer.TranslateMessage("Please select an entity."), FormLocalizer.Translate("Validation Error"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }

                _parameters["EntityId"] = Convert.ToInt32(_entityLookup.SelectedValue);
            }

            return true;
        }
    }
}
