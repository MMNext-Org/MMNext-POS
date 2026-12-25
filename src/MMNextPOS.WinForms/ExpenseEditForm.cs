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
    public partial class ExpenseEditForm : EditFormBase
    {
        private readonly IExpenseTypeService? _expenseTypeService;
        private readonly ILocationService? _locationService;
        private readonly IUserService? _userService;

        private Expense _expense = null!;
        private bool _isNew = true;

        private NativeTextEdit _expenseNoEdit = null!;
        private NativeLookUpEdit _expenseTypeLookup = null!;
        private NativeDateEdit _expenseDateEdit = null!;
        private NativeSpinEdit _amountEdit = null!;
        private NativeLookUpEdit _locationLookup = null!;
        private NativeLookUpEdit _paidByLookup = null!;
        private NativeMemoEdit _notesEdit = null!;
        private NativeComboBoxEdit _statusCombo = null!;

        // Single public constructor (multiple service constructors are
        // ambiguous for DI ValidateOnBuild). Resolved from DI by
        // ExpensesListPage; services populate the
        // Expense Type / Location / Paid By lookups (previously left empty,
        // so the required Expense Type could never be selected).
        public ExpenseEditForm(
            IExpenseTypeService expenseTypeService,
            ILocationService locationService,
            IUserService userService)
            : this(new Expense(), expenseTypeService, locationService, userService) { }

        private ExpenseEditForm(
            Expense expense,
            IExpenseTypeService? expenseTypeService,
            ILocationService? locationService,
            IUserService? userService)
        {
            _expense = expense ?? new Expense();
            _expenseTypeService = expenseTypeService;
            _locationService = locationService;
            _userService = userService;
            _isNew = _expense.Id == 0;

            InitializeComponent();
            LoadEntityData(_expense);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _ = RunAsync(PopulateLookupsAsync);
        }

        private async Task PopulateLookupsAsync(CancellationToken cancellationToken)
        {
            if (_expenseTypeService != null)
            {
                var selected = _expenseTypeLookup.EditValue;
                var types = await _expenseTypeService.GetAllAsync(cancellationToken);
                _expenseTypeLookup.Properties.DataSource = types.OrderBy(t => t.Name).ToList();
                if (selected != null) _expenseTypeLookup.EditValue = selected;
            }

            if (_locationService != null)
            {
                var selected = _locationLookup.EditValue;
                var locations = await _locationService.GetAllAsync(cancellationToken);
                _locationLookup.Properties.DataSource = locations.OrderBy(l => l.Name).ToList();
                if (selected != null) _locationLookup.EditValue = selected;
            }

            if (_userService != null)
            {
                var selected = _paidByLookup.EditValue;
                var users = await _userService.GetAllAsync(cancellationToken);
                _paidByLookup.Properties.DataSource = users.OrderBy(u => u.Username).ToList();
                if (selected != null) _paidByLookup.EditValue = selected;
            }

            ValidateForm();
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Expense" : "Edit Expense";
            Size = new Size(600, 500);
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
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 9; i++)
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Expense No
            mainLayout.Controls.Add(CreateLabel("Expense # *:"), 0, 0);
            _expenseNoEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            _expenseNoEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_expenseNoEdit, 1, 0);

            // Expense Type
            mainLayout.Controls.Add(CreateLabel("Expense Type *:"), 0, 1);
            _expenseTypeLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select expense type...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = NativeBestFitMode.BestFitResizePopup,
                    SearchMode = NativeSearchMode.AutoFilter
                }
            };
            _expenseTypeLookup.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_expenseTypeLookup, 1, 1);

            // Date
            mainLayout.Controls.Add(CreateLabel("Date *:"), 0, 2);
            _expenseDateEdit = new NativeDateEdit
            {
                Dock = DockStyle.Fill,
                EditValue = DateTime.Today,
                Properties =
                {
                    AutoHeight = false,
                    CalendarView = NativeCalendarView.Classic
                }
            };
            _expenseDateEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_expenseDateEdit, 1, 2);

            // Amount
            mainLayout.Controls.Add(CreateLabel("Amount *:"), 0, 3);
            _amountEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { AutoHeight = false, MinValue = 0, MaxValue = 999999999, IsFloatValue = true, Increment = 0.01m }
            };
            _amountEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_amountEdit, 1, 3);

            // Location
            mainLayout.Controls.Add(CreateLabel("Location:"), 0, 4);
            _locationLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select location...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = NativeBestFitMode.BestFitResizePopup,
                    SearchMode = NativeSearchMode.AutoFilter
                }
            };
            mainLayout.Controls.Add(_locationLookup, 1, 4);

            // Paid By (User)
            mainLayout.Controls.Add(CreateLabel("Paid By:"), 0, 5);
            _paidByLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
            {
                DisplayMember = "Username",
                ValueMember = "Id",
                NullText = "Select user...",
                ShowHeader = false,
                AutoHeight = false,
                BestFitMode = NativeBestFitMode.BestFitResizePopup,
                SearchMode = NativeSearchMode.AutoFilter
            }
            };
            mainLayout.Controls.Add(_paidByLookup, 1, 5);

            // Status
            mainLayout.Controls.Add(CreateLabel("Status:"), 0, 6);
            _statusCombo = new NativeComboBoxEdit
            {
                Dock = DockStyle.Fill,
                Properties =
            {
                AutoHeight = false,
                TextEditStyle = NativeTextEditStyle.DisableTextEditor,
                Items = { "Active", "Closed" }
            }
            };
            _statusCombo.SelectedIndex = 0;
            mainLayout.Controls.Add(_statusCombo, 1, 6);

            // Notes
            mainLayout.Controls.Add(CreateLabel("Notes:"), 0, 7);
            _notesEdit = new NativeMemoEdit
            {
                Dock = DockStyle.Fill,
                Properties = { AutoHeight = false, MaxLength = 500 }
            };
            mainLayout.Controls.Add(_notesEdit, 1, 7);

            // Paid Amount (summary)
            mainLayout.Controls.Add(CreateLabel("Paid Amount:"), 0, 8);
            var _paidAmountDisplay = new NativeLabel
            {
                Dock = DockStyle.Fill,
                Text = "0.00",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } },
                Padding = new Padding(0, 0, 10, 0)
            };
            mainLayout.Controls.Add(_paidAmountDisplay, 1, 8);

            ContentPanel.Controls.Add(mainLayout);

            _okButton.Enabled = _isNew;
            _okButton.Click += (s, e) => { if (ValidateForm()) DialogResult = DialogResult.OK; };
            _cancelButton.Click += (s, e) => DialogResult = DialogResult.Cancel;
        }

        protected override bool ValidateForm()
        {
            bool isValid = true;

            if (string.IsNullOrWhiteSpace(_expenseNoEdit.Text))
                isValid = false;

            if (_expenseTypeLookup?.EditValue == null)
                isValid = false;

            if (_expenseDateEdit?.EditValue == null)
                isValid = false;

            if (_amountEdit == null || _amountEdit.Value <= 0m)
                isValid = false;

            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var expense = (Expense)entity;
            _expense = expense;
            _expenseNoEdit.Text = expense.ExpenseNo;

            if (expense.ExpenseTypeId > 0)
                _expenseTypeLookup.EditValue = expense.ExpenseTypeId;

            _expenseDateEdit.EditValue = expense.ExpenseDate;
            _amountEdit.Value = expense.Amount;
            if (expense.LocationId.HasValue)
                _locationLookup.EditValue = expense.LocationId.Value;

            if (expense.CreatedByUserId.HasValue)
                _paidByLookup.EditValue = expense.CreatedByUserId.Value;

            _statusCombo.Text = expense.Status;

            _notesEdit.Text = string.IsNullOrWhiteSpace(expense.Notes) ? null : expense.Notes.Trim();

            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            var expense = (Expense)entity;
            expense.ExpenseNo = _expenseNoEdit.Text.Trim();
            expense.ExpenseTypeId = _expenseTypeLookup.EditValue == null ? 0 : Convert.ToInt32(_expenseTypeLookup.EditValue);
            expense.ExpenseDate = _expenseDateEdit.DateTime;
            expense.Amount = _amountEdit.Value;
            expense.LocationId = _locationLookup.EditValue == null ? (int?)null : Convert.ToInt32(_locationLookup.EditValue);
            expense.CreatedByUserId = _paidByLookup.EditValue == null ? (int?)null : Convert.ToInt32(_paidByLookup.EditValue);
            expense.Status = _statusCombo.Text;
            expense.Notes = string.IsNullOrWhiteSpace(_notesEdit.Text) ? null : _notesEdit.Text.Trim();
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
