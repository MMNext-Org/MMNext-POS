using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public sealed class RecurringExpenseTemplateEditForm : EditFormBase
    {
        private readonly IExpenseTypeService _expenseTypeService;
        private readonly ILocationService _locationService;
        private readonly ISupplierService _supplierService;
        private RecurringExpenseTemplate _template = null!;
        private TextEdit _nameEdit = null!;
        private LookUpEdit _expenseTypeLookup = null!;
        private LookUpEdit _locationLookup = null!;
        private LookUpEdit _vendorLookup = null!;
        private ComboBoxEdit _frequencyCombo = null!;
        private SpinEdit _amountEdit = null!;
        private ComboBoxEdit _paymentMethodCombo = null!;
        private DateEdit _startDateEdit = null!;
        private DateEdit _endDateEdit = null!;
        private CheckEdit _activeCheck = null!;
        private TextEdit _descriptionEdit = null!;
        private MemoEdit _notesEdit = null!;

        public RecurringExpenseTemplateEditForm(
            IExpenseTypeService expenseTypeService,
            ILocationService locationService,
            ISupplierService supplierService)
        {
            _expenseTypeService = expenseTypeService ?? throw new ArgumentNullException(nameof(expenseTypeService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
            InitializeComponent();
        }

        public async Task PrepareAsync(RecurringExpenseTemplate template, CancellationToken cancellationToken = default)
        {
            _template = template ?? throw new ArgumentNullException(nameof(template));
            var types = await _expenseTypeService.GetAllAsync(cancellationToken).ConfigureAwait(true);
            var locations = await _locationService.GetAllAsync(cancellationToken).ConfigureAwait(true);
            var vendors = await _supplierService.GetAllAsync(cancellationToken).ConfigureAwait(true);
            _expenseTypeLookup.Properties.DataSource = types.Where(type => type.IsActive).ToList();
            _locationLookup.Properties.DataSource = locations
                .Where(location => location.IsActive || location.Id == template.LocationId)
                .Prepend(new Location { Id = 0, Name = "None" })
                .ToList();
            _vendorLookup.Properties.DataSource = vendors
                .Where(vendor => vendor.IsActive || vendor.Id == template.VendorId)
                .Prepend(new Supplier { Id = 0, Name = "None" })
                .ToList();
            LoadEntityData(template);
        }

        private void InitializeComponent()
        {
            Text = "Recurring Expense Schedule";
            Size = new Size(680, 740);
            MinimumSize = new Size(640, 720);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 12,
                Padding = new Padding(18, 16, 18, 76)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (var row = 0; row < 12; row++)
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

            _nameEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100, NullValuePrompt = "e.g. Shop rent" } };
            AddRow(layout, "Schedule name *", _nameEdit, 0);

            _expenseTypeLookup = new LookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select expense type...",
                    ShowHeader = false,
                    SearchMode = DevExpress.XtraEditors.Controls.SearchMode.AutoFilter
                }
            };
            AddRow(layout, "Expense type *", _expenseTypeLookup, 1);

            _locationLookup = CreateOptionalLookup();
            AddRow(layout, "Location", _locationLookup, 2);

            _vendorLookup = CreateOptionalLookup();
            AddRow(layout, "Vendor", _vendorLookup, 3);

            _amountEdit = new SpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MinValue = 0.01m, MaxValue = 999999999999m, IsFloatValue = true, Increment = 0.01m, Mask = { EditMask = "n2" } }
            };
            AddRow(layout, "Amount *", _amountEdit, 4);

            _paymentMethodCombo = new ComboBoxEdit { Dock = DockStyle.Fill };
            _paymentMethodCombo.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
            _paymentMethodCombo.Properties.Items.AddRange(new[] { "Cash", "Card", "Bank Transfer", "Mobile" });
            AddRow(layout, "Payment method *", _paymentMethodCombo, 5);

            _frequencyCombo = new ComboBoxEdit { Dock = DockStyle.Fill };
            _frequencyCombo.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
            _frequencyCombo.Properties.Items.AddRange(new[]
            {
                ExpenseRecurrenceFrequency.Daily,
                ExpenseRecurrenceFrequency.Weekly,
                ExpenseRecurrenceFrequency.Monthly,
                ExpenseRecurrenceFrequency.Yearly
            });
            AddRow(layout, "Repeat *", _frequencyCombo, 6);

            _startDateEdit = new DateEdit
            {
                Dock = DockStyle.Fill,
                Properties = { CalendarView = DevExpress.XtraEditors.Repository.CalendarView.Classic }
            };
            AddRow(layout, "First due date *", _startDateEdit, 7);

            _endDateEdit = new DateEdit
            {
                Dock = DockStyle.Fill,
                Properties = { CalendarView = DevExpress.XtraEditors.Repository.CalendarView.Classic, NullDate = DateTime.MinValue, NullText = "No end date" }
            };
            AddRow(layout, "End date", _endDateEdit, 8);

            _descriptionEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            AddRow(layout, "Description", _descriptionEdit, 9);

            _notesEdit = new MemoEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            AddRow(layout, "Notes", _notesEdit, 10);

            _activeCheck = new CheckEdit { Text = "Schedule is active", Dock = DockStyle.Left };
            AddRow(layout, "Status", _activeCheck, 11);
            Controls.Add(layout);

            _nameEdit.EditValueChanged += ValidateOnValueChanged;
            _expenseTypeLookup.EditValueChanged += ValidateOnValueChanged;
            _amountEdit.EditValueChanged += ValidateOnValueChanged;
            _paymentMethodCombo.EditValueChanged += ValidateOnValueChanged;
            _frequencyCombo.EditValueChanged += ValidateOnValueChanged;
            _startDateEdit.EditValueChanged += ValidateOnValueChanged;
            _endDateEdit.EditValueChanged += ValidateOnValueChanged;
        }

        private static void AddRow(TableLayoutPanel layout, string label, Control editor, int row)
        {
            layout.Controls.Add(new LabelControl
            {
                Text = label,
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Far } },
                Padding = new Padding(0, 0, 10, 0)
            }, 0, row);
            layout.Controls.Add(editor, 1, row);
        }

        private static LookUpEdit CreateOptionalLookup()
            => new()
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "None",
                    ShowHeader = false,
                    SearchMode = DevExpress.XtraEditors.Controls.SearchMode.AutoFilter
                }
            };

        public override void LoadEntityData(object entity)
        {
            _template = (RecurringExpenseTemplate)entity;
            Text = _template.Id == 0 ? "New Recurring Expense" : "Edit Recurring Expense";
            _nameEdit.Text = _template.TemplateName;
            _expenseTypeLookup.EditValue = _template.ExpenseTypeId > 0 ? _template.ExpenseTypeId : null;
            _locationLookup.EditValue = _template.LocationId ?? 0;
            _vendorLookup.EditValue = _template.VendorId ?? 0;
            _amountEdit.Value = _template.Amount;
            _paymentMethodCombo.Text = string.IsNullOrWhiteSpace(_template.PaymentMethod) ? "Cash" : _template.PaymentMethod;
            _frequencyCombo.Text = string.IsNullOrWhiteSpace(_template.Frequency) ? ExpenseRecurrenceFrequency.Monthly : _template.Frequency;
            _startDateEdit.DateTime = _template.StartDate.Date;
            _startDateEdit.Enabled = _template.Id == 0;
            _endDateEdit.EditValue = _template.EndDate;
            _descriptionEdit.Text = _template.Description;
            _notesEdit.Text = _template.Notes;
            _activeCheck.Checked = _template.IsActive;
            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            var template = (RecurringExpenseTemplate)entity;
            template.TemplateName = _nameEdit.Text.Trim();
            template.ExpenseTypeId = _expenseTypeLookup.EditValue == null ? 0 : Convert.ToInt32(_expenseTypeLookup.EditValue);
            template.LocationId = GetOptionalLookupId(_locationLookup);
            template.VendorId = GetOptionalLookupId(_vendorLookup);
            template.Amount = _amountEdit.Value;
            template.PaymentMethod = _paymentMethodCombo.Text;
            template.Frequency = _frequencyCombo.Text;
            template.StartDate = _startDateEdit.DateTime.Date;
            template.EndDate = IsEndDateEmpty() ? null : _endDateEdit.DateTime.Date;
            template.Description = string.IsNullOrWhiteSpace(_descriptionEdit.Text) ? null : _descriptionEdit.Text.Trim();
            template.Notes = string.IsNullOrWhiteSpace(_notesEdit.Text) ? null : _notesEdit.Text.Trim();
            template.IsActive = _activeCheck.Checked;
            if (template.Id == 0)
            {
                template.NextDueDate = template.StartDate;
                template.DayOfMonth = template.StartDate.Day;
            }
        }

        protected override bool ValidateForm()
        {
            var valid = !string.IsNullOrWhiteSpace(_nameEdit.Text)
                && _expenseTypeLookup.EditValue != null
                && _amountEdit.Value > 0m
                && _paymentMethodCombo.SelectedIndex >= 0
                && _frequencyCombo.SelectedIndex >= 0
                && _startDateEdit.EditValue != null
                && (IsEndDateEmpty() || _endDateEdit.DateTime.Date >= _startDateEdit.DateTime.Date);
            _okButton.Enabled = valid;
            return valid;
        }

        private bool IsEndDateEmpty()
            => _endDateEdit.EditValue == null || _endDateEdit.DateTime == DateTime.MinValue;

        private static int? GetOptionalLookupId(LookUpEdit lookup)
        {
            var id = lookup.EditValue == null ? 0 : Convert.ToInt32(lookup.EditValue);
            return id > 0 ? id : null;
        }

        private void ValidateOnValueChanged(object? sender, EventArgs e)
            => ValidateForm();
    }
}
