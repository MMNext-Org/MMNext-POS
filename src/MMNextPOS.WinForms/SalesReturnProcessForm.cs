using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public sealed class SalesReturnProcessForm : Form
    {
        private readonly ISalesService _salesService;
        private readonly Guid _requestId = Guid.NewGuid();
        private readonly ComboBox _saleSelector = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 440 };
        private readonly DataGridView _linesGrid = new()
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoGenerateColumns = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            RowHeadersVisible = false
        };
        private readonly TextBox _reasonBox = new() { MaxLength = 500, Dock = DockStyle.Fill };
        private readonly ComboBox _refundMethod = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
        private readonly Label _statusLabel = new() { AutoSize = true, ForeColor = Color.DarkSlateGray };
        private readonly Button _processButton = new() { Text = "Process return", Width = 130, Height = 34 };
        private bool _loadingLines;

        public SalesReturnProcessForm(ISalesService salesService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            Text = "Process Sales Return";
            Size = new Size(900, 600);
            MinimumSize = new Size(760, 500);
            StartPosition = FormStartPosition.CenterParent;

            BuildLayout();
            Shown += async (_, _) => await LoadSalesAsync();
            _saleSelector.SelectedIndexChanged += async (_, _) => await LoadSelectedSaleLinesAsync();
            _processButton.Click += async (_, _) => await ProcessReturnAsync();
        }

        private void BuildLayout()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                ColumnCount = 2,
                RowCount = 5
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));

            layout.Controls.Add(new Label { Text = "Original sale", TextAlign = ContentAlignment.MiddleRight, Dock = DockStyle.Fill }, 0, 0);
            layout.Controls.Add(_saleSelector, 1, 0);

            _linesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "SaleDetailId", HeaderText = "Sale line", Width = 90, ReadOnly = true });
            _linesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ProductId", HeaderText = "Product ID", Width = 90, ReadOnly = true });
            _linesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "OriginalQuantity", HeaderText = "Sold", Width = 65, ReadOnly = true });
            _linesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "AlreadyReturned", HeaderText = "Returned", Width = 75, ReadOnly = true });
            _linesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "AvailableQuantity", HeaderText = "Available", Width = 75, ReadOnly = true });
            _linesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "UnitPrice", HeaderText = "Original unit price", Width = 120, ReadOnly = true, DefaultCellStyle = { Format = "N2" } });
            _linesGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ReturnQuantity", HeaderText = "Return qty", Width = 90, ReadOnly = false });
            _linesGrid.CellValidating += LinesGrid_CellValidating;
            layout.Controls.Add(_linesGrid, 0, 1);
            layout.SetColumnSpan(_linesGrid, 2);

            layout.Controls.Add(new Label { Text = "Reason", TextAlign = ContentAlignment.MiddleRight, Dock = DockStyle.Fill }, 0, 2);
            layout.Controls.Add(_reasonBox, 1, 2);

            layout.Controls.Add(new Label { Text = "Ledger method", TextAlign = ContentAlignment.MiddleRight, Dock = DockStyle.Fill }, 0, 3);
            var methodRow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            _refundMethod.Items.AddRange(new object[] { "Original payment method", "Cash", "Card", "Mobile", "Bank" });
            _refundMethod.SelectedIndex = 0;
            methodRow.Controls.Add(_refundMethod);
            methodRow.Controls.Add(new Label
            {
                Text = "Records a local ledger reversal only; it does not issue an external card/bank/mobile refund.",
                AutoSize = true,
                Padding = new Padding(8, 8, 0, 0),
                ForeColor = Color.DimGray
            });
            layout.Controls.Add(methodRow, 1, 3);

            var bottom = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight };
            _statusLabel.Padding = new Padding(0, 10, 0, 0);
            bottom.Controls.Add(_statusLabel);
            bottom.Controls.Add(_processButton);
            var cancel = new Button { Text = "Close", Width = 90, Height = 34, DialogResult = DialogResult.Cancel };
            bottom.Controls.Add(cancel);
            layout.Controls.Add(bottom, 0, 4);
            layout.SetColumnSpan(bottom, 2);

            Controls.Add(layout);
            AcceptButton = _processButton;
            CancelButton = cancel;
        }

        private async Task LoadSalesAsync()
        {
            try
            {
                _statusLabel.Text = "Loading recent sales…";
                var sales = await _salesService.GetAllAsync();
                var options = sales
                    .Where(sale => string.Equals(sale.Status, "Completed", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(sale.Status, "PartiallyReturned", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(sale => sale.SaleDate)
                    .Select(sale => new SaleOption(sale))
                    .ToList();
                _saleSelector.DataSource = options;
                _statusLabel.Text = options.Count == 0 ? "No completed sales with remaining return eligibility." : string.Empty;
            }
            catch (Exception exception)
            {
                _statusLabel.Text = "Could not load sales.";
                MessageBox.Show(this, exception.Message, "Sales Returns", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task LoadSelectedSaleLinesAsync()
        {
            if (_loadingLines || _saleSelector.SelectedItem is not SaleOption option) return;
            _loadingLines = true;
            try
            {
                _linesGrid.Rows.Clear();
                var lines = await _salesService.GetReturnableLinesAsync(option.Sale.Id);
                foreach (var line in lines)
                {
                    var rowIndex = _linesGrid.Rows.Add(
                        line.SaleDetailId,
                        line.ProductId,
                        line.OriginalQuantity,
                        line.AlreadyReturnedQuantity,
                        line.AvailableQuantity,
                        line.UnitPrice,
                        0);
                    _linesGrid.Rows[rowIndex].Tag = line;
                }
                _statusLabel.Text = lines.Count == 0 ? "No quantities remain available to return." : string.Empty;
            }
            catch (Exception exception)
            {
                _statusLabel.Text = "Could not load sale lines.";
                MessageBox.Show(this, exception.Message, "Sales Returns", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _loadingLines = false;
            }
        }

        private void LinesGrid_CellValidating(object? sender, DataGridViewCellValidatingEventArgs e)
        {
            if (_linesGrid.Columns[e.ColumnIndex].Name != "ReturnQuantity") return;
            var row = _linesGrid.Rows[e.RowIndex];
            var available = Convert.ToInt32(row.Cells["AvailableQuantity"].Value);
            if (!int.TryParse(Convert.ToString(e.FormattedValue), out var quantity) || quantity < 0 || quantity > available)
            {
                e.Cancel = true;
                MessageBox.Show(this, $"Enter a whole number from 0 to {available}.", "Invalid return quantity", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private async Task ProcessReturnAsync()
        {
            if (_saleSelector.SelectedItem is not SaleOption option)
            {
                MessageBox.Show(this, "Select an original sale first.", "Sales Returns", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!_linesGrid.EndEdit()) return;
            var lines = new List<SalesReturnLineRequest>();
            foreach (DataGridViewRow row in _linesGrid.Rows)
            {
                var quantity = int.TryParse(Convert.ToString(row.Cells["ReturnQuantity"].Value), out var parsed) ? parsed : 0;
                if (quantity <= 0) continue;
                var line = (SalesReturnableLineInfo)row.Tag!;
                lines.Add(new SalesReturnLineRequest
                {
                    SaleDetailId = line.SaleDetailId,
                    ProductId = line.ProductId,
                    Quantity = quantity,
                    UnitPrice = line.UnitPrice
                });
            }
            if (lines.Count == 0)
            {
                MessageBox.Show(this, "Enter a positive return quantity for at least one line.", "Sales Returns", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _processButton.Enabled = false;
            try
            {
                var selectedMethod = _refundMethod.SelectedIndex <= 0 ? null : _refundMethod.SelectedItem?.ToString();
                var result = await _salesService.ProcessReturnAsync(new SalesReturnRequest
                {
                    RequestId = _requestId,
                    SaleId = option.Sale.Id,
                    Reason = string.IsNullOrWhiteSpace(_reasonBox.Text) ? null : _reasonBox.Text.Trim(),
                    RefundMethod = selectedMethod,
                    Lines = lines
                });
                MessageBox.Show(this,
                    $"Return {result.ReturnNo} recorded for {result.TotalAmount:N2}. Stock and the local ledger were updated. No external payment refund was initiated.",
                    "Return processed", MessageBoxButtons.OK, MessageBoxIcon.Information);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception exception)
            {
                _statusLabel.Text = "Return was not completed; correct any issue and retry.";
                MessageBox.Show(this, exception.Message, "Return not processed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _processButton.Enabled = true;
            }
        }

        private sealed class SaleOption
        {
            public SaleOption(Sale sale) => Sale = sale;
            public Sale Sale { get; }
            public override string ToString() => $"Sale #{Sale.Id} · {Sale.SaleDate:g} · {Sale.TotalAmount:N2} · {(Sale.CustomerId.HasValue ? $"Customer {Sale.CustomerId}" : "Walk-in")}";
        }
    }
}
