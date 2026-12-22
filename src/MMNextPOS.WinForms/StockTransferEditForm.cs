using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.WinForms
{
    public partial class StockTransferEditForm : EditFormBase
    {
        private readonly IStockTransferService? _service;
        private readonly ILocationRepository? _locationRepo;
        private readonly IProductRepository? _productRepo;
        private readonly IStockTransferDetailRepository? _detailRepo;
        private readonly IUnitOfWork? _unitOfWork;
        private readonly IAuditService? _auditService;

        private StockTransfer _entity = new();
        private List<StockTransferDetail> _details = new();
        private bool _isNew = true;

        private NativeLookUpEdit? _fromLocationEdit;
        private NativeLookUpEdit? _toLocationEdit;
        private NativeDateEdit? _transferDateEdit;
        private NativeMemoEdit? _notesEdit;
        private DataGridView? _detailsGrid;
        private NativeButton? _addDetailButton;
        private NativeButton? _removeDetailButton;

        public StockTransferEditForm() : this(null) { }

        public StockTransferEditForm(
            StockTransfer? entity = null,
            IStockTransferService? service = null,
            ILocationRepository? locationRepo = null,
            IProductRepository? productRepo = null,
            IStockTransferDetailRepository? detailRepo = null,
            IUnitOfWork? unitOfWork = null,
            IAuditService? auditService = null)
        {
            _entity = entity ?? new StockTransfer();
            _service = service;
            _locationRepo = locationRepo;
            _productRepo = productRepo;
            _detailRepo = detailRepo;
            _unitOfWork = unitOfWork;
            _auditService = auditService;
            _isNew = _entity.Id == 0;

            InitializeComponent();
            LoadEntityData(_entity);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Stock Transfer" : "Edit Stock Transfer";
            Size = new Size(700, 600);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 8,
                Padding = new Padding(15)
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));

            // CreateLabel
            mainLayout.Controls.Add(CreateLabelControl("From Location *:"), 0, 0);
            _fromLocationEdit = new NativeLookUpEdit { Dock = DockStyle.Fill, Properties = { DisplayMember = "Name", ValueMember = "Id", NullText = "Select location..." } };
            mainLayout.Controls.Add(_fromLocationEdit, 1, 0);

            mainLayout.Controls.Add(CreateLabelControl("To Location *:"), 0, 1);
            _toLocationEdit = new NativeLookUpEdit { Dock = DockStyle.Fill, Properties = { DisplayMember = "Name", ValueMember = "Id", NullText = "Select location..." } };
            mainLayout.Controls.Add(_toLocationEdit, 1, 1);

            mainLayout.Controls.Add(CreateLabelControl("Transfer Date:"), 0, 2);
            _transferDateEdit = new NativeDateEdit { Dock = DockStyle.Fill, Properties = { ShowToday = true } };
            mainLayout.Controls.Add(_transferDateEdit, 1, 2);

            mainLayout.Controls.Add(CreateLabelControl("Notes:"), 0, 3);
            _notesEdit = new NativeMemoEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            mainLayout.Controls.Add(_notesEdit, 1, 3);

            mainLayout.Controls.Add(new NativeLabel(), 0, 4);

            // Details grid
            var detailPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
            detailPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            detailPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));

            _detailsGrid = NativeGridHelper.CreateListGrid();
            _detailsGrid.Columns.AddRange(
                NativeGridHelper.TextColumn("ProductId", "Product ID", 120),
                NativeGridHelper.TextColumn("Quantity", "Qty", 80),
                NativeGridHelper.TextColumn("UnitPrice", "Unit Price", 120, "c2"),
                NativeGridHelper.TextColumn("SerialNumber", "Serial #", 150),
                NativeGridHelper.TextColumn("Notes", "Notes", 200));
            NativeGridHelper.FinalizeColumns<StockTransferDetail>(_detailsGrid);
            detailPanel.Controls.Add(_detailsGrid, 0, 0);

            var buttonPanel = new NativePanel { Dock = DockStyle.Fill };
            _addDetailButton = new NativeButton { Text = "Add", Dock = DockStyle.Top, Width = 100, Height = 35 };
            _addDetailButton.Click += OnAddDetailAsync;
            _removeDetailButton = new NativeButton { Text = "Remove", Dock = DockStyle.Top, Width = 100, Height = 35 };
            _removeDetailButton.Click += OnRemoveDetail;
            buttonPanel.Controls.Add(_addDetailButton);
            buttonPanel.Controls.Add(_removeDetailButton);
            detailPanel.Controls.Add(buttonPanel, 1, 0);

            mainLayout.Controls.Add(detailPanel, 1, 5);
            mainLayout.Controls.Add(new NativeLabel(), 0, 6);

            var buttonsRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3 };
            buttonsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            buttonsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            buttonsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            buttonsRow.Controls.Add(_okButton, 1, 0);
            buttonsRow.Controls.Add(_cancelButton, 2, 0);
            mainLayout.Controls.Add(buttonsRow, 1, 7);

            ContentPanel.Controls.Add(mainLayout);

            if (_isNew) _transferDateEdit.DateTime = DateTime.UtcNow;
        }

        private static NativeLabel CreateLabelControl(string text)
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

        private async void LoadEntityData(StockTransfer entity)
        {
            _entity = entity;
            if (_fromLocationEdit != null) _fromLocationEdit.EditValue = entity.FromLocationId > 0 ? entity.FromLocationId : null;
            if (_toLocationEdit != null) _toLocationEdit.EditValue = entity.ToLocationId > 0 ? entity.ToLocationId : null;
            if (_transferDateEdit != null) _transferDateEdit.DateTime = entity.TransferDate;
            if (_notesEdit != null) _notesEdit.Text = entity.Notes ?? string.Empty;

            await LoadLocationsAsync();
            await LoadDetailsAsync();
        }

        private async Task LoadLocationsAsync()
        {
            if (_locationRepo == null) return;
            try
            {
                var locations = await _locationRepo.GetAllAsync();
                if (_fromLocationEdit != null)
                {
                    _fromLocationEdit.Properties.DisplayMember = "Name";
                    _fromLocationEdit.Properties.ValueMember = "Id";
                    _fromLocationEdit.Properties.DataSource = locations.OrderBy(l => l.Name).ToList();
                }
                if (_toLocationEdit != null)
                {
                    _toLocationEdit.Properties.DisplayMember = "Name";
                    _toLocationEdit.Properties.ValueMember = "Id";
                    _toLocationEdit.Properties.DataSource = locations.OrderBy(l => l.Name).ToList();
                }
            }
            catch { }
        }

        private async Task LoadDetailsAsync()
        {
            if (_detailRepo == null) return;
            if (_entity.Id > 0)
            {
                try
                {
                    var allDetails = await _detailRepo.GetAllAsync();
                    _details = allDetails.Where(d => d.StockTransferId == _entity.Id).ToList();
                }
                catch { }
            }
            if (_detailsGrid != null) _detailsGrid.DataSource = _details;
            _detailsGrid?.Refresh();
        }

        private void OnAddDetailAsync(object? sender, EventArgs e)
        {
            if (_productRepo == null) { ShowError("Product service not available."); return; }
            ShowError("Add detail functionality to be implemented."); // Simplified: would need product picker
        }

        private void OnRemoveDetail(object? sender, EventArgs e)
        {
            if (_detailsGrid == null || _details == null) return;
            if (_detailsGrid.CurrentRow?.DataBoundItem is StockTransferDetail detail)
            {
                _details.Remove(detail);
                _detailsGrid.DataSource = null;
                _detailsGrid.DataSource = _details;
                _detailsGrid.Refresh();
            }
        }

        protected override bool ValidateForm()
        {
            if (_fromLocationEdit?.EditValue is not int fromId || fromId <= 0) { ShowError("From location required."); return false; }
            if (_toLocationEdit?.EditValue is not int toId || toId <= 0) { ShowError("To location required."); return false; }
            if (fromId == toId) { ShowError("From and To locations must differ."); return false; }
            return true;
        }

        public StockTransfer GetEntity() => _entity;
        public List<StockTransferDetail> GetDetails() => _details;

        public async Task<bool> SaveAsync()
        {
            try
            {
                if (!ValidateForm()) return false;
                if (_service == null) { ShowError("Service not available."); return false; }

                SaveEntityData(_entity);
                if (_isNew)
                {
                    var created = await _service.CreateTransferAsync(_entity, _details, 1, CancellationToken.None);
                    _entity = created;
                }
                else
                {
                    await _service.ReleaseTransferAsync(_entity.Id, 1, CancellationToken.None);
                }
                return true;
            }
            catch (Exception ex)
            {
                ShowError($"Save failed: {ex.Message}");
                return false;
            }
        }

        public override void SaveEntityData(object entity)
        {
            var transfer = (StockTransfer)entity;
            transfer.TransferNo = _entity.TransferNo;
            transfer.FromLocationId = _fromLocationEdit?.EditValue is int fromId ? fromId : transfer.FromLocationId;
            transfer.ToLocationId = _toLocationEdit?.EditValue is int toId ? toId : transfer.ToLocationId;
            transfer.TransferDate = _transferDateEdit?.DateTime ?? transfer.TransferDate;
            transfer.Notes = _notesEdit?.Text;
            transfer.Status = _entity.Status;
        }
    }
}
