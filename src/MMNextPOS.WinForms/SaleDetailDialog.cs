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
    /// <summary>
    /// Invoice detail for one sale (opened by double-clicking the sales
    /// list): header info, line items, totals, receipt reprint and return.
    /// DialogResult.OK means a return was processed and the list should reload.
    /// </summary>
    public class SaleDetailDialog : AsyncFormBase
    {
        public SaleDetailDialog(
            Sale sale,
            IReadOnlyList<SaleDetail> details,
            IReadOnlyDictionary<int, string> productNames,
            Func<Task> printReceipt,
            Func<Task<bool>> processReturn)
        {
            Text = "Sale Details";
            Size = new Size(860, 640);
            MinimumSize = new Size(720, 520);
            StartPosition = FormStartPosition.CenterParent;

            var invoice = string.IsNullOrWhiteSpace(sale.InvoiceNo) ? $"#{sale.Id}" : sale.InvoiceNo;
            var header = new NativeLabel
            {
                Text = $"{invoice}   •   {sale.SaleDate.ToLocalTime():yyyy-MM-dd HH:mm}   •   " +
                       $"{(string.IsNullOrWhiteSpace(sale.CustomerName) ? "Walk-in" : sale.CustomerName)}" +
                       $"{(string.IsNullOrWhiteSpace(sale.CustomerPhone) ? string.Empty : $" ({sale.CustomerPhone})")}   •   " +
                       $"{sale.PaymentMethod ?? "-"}   •   {sale.Status}",
                Font = BrandTheme.HeadingFont,
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Top,
                Height = 52,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(14, 0, 14, 0)
            };

            var grid = NativeGridHelper.CreateListGrid();
            grid.Columns.AddRange(new DataGridViewColumn[]
            {
                new DataGridViewTextBoxColumn { Name = "Product", HeaderText = "Product", Width = 300 },
                new DataGridViewTextBoxColumn { Name = "Qty", HeaderText = "Qty", Width = 80 },
                new DataGridViewTextBoxColumn { Name = "UnitPrice", HeaderText = "Unit Price", Width = 130 },
                new DataGridViewTextBoxColumn { Name = "Discount", HeaderText = "Discount", Width = 120 },
                new DataGridViewTextBoxColumn { Name = "Tax", HeaderText = "Tax", Width = 110 },
                new DataGridViewTextBoxColumn { Name = "LineTotal", HeaderText = "Line Total", Width = 140 }
            });
            foreach (var detail in details)
            {
                grid.Rows.Add(
                    productNames.TryGetValue(detail.ProductId, out var name) ? name : $"#{detail.ProductId}",
                    detail.Quantity,
                    detail.UnitPrice.ToString("#,##0"),
                    detail.DiscountAmount.ToString("#,##0"),
                    detail.TaxAmount.ToString("#,##0"),
                    detail.LineTotal.ToString("#,##0"));
            }

            var totals = new NativeLabel
            {
                Text = $"Subtotal: {sale.SubTotal:#,##0} Ks    Discount: {sale.DiscountAmount:#,##0} Ks    " +
                       $"Tax: {sale.TaxAmount:#,##0} Ks    Total: {sale.TotalAmount:#,##0} Ks    " +
                       $"Paid: {sale.PaidAmount:#,##0} Ks    Change: {sale.ChangeAmount:#,##0} Ks",
                Font = new Font(BrandTheme.FontFamily, 11.5F, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.CreamAlt,
                Dock = DockStyle.Bottom,
                Height = 52,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(14, 0, 14, 0),
                AutoEllipsis = true
            };

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 68,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(10, 10, 10, 10),
                BackColor = BrandTheme.Surface
            };

            var printButton = new NativeButton { Text = "Print Receipt", Width = 190, Height = 48, Margin = new Padding(4, 0, 4, 0) };
            BrandTheme.StylePrimaryButton(printButton);
            printButton.Click += async (s, e) => await printReceipt();

            var returnButton = new NativeButton
            {
                Text = "↩ Return",
                Width = 160,
                Height = 48,
                Margin = new Padding(4, 0, 4, 0),
                Enabled = sale.Status is "Completed" or "PartiallyReturned"
            };
            BrandTheme.StyleWarningButton(returnButton);
            returnButton.Click += async (s, e) =>
            {
                if (await processReturn())
                    DialogResult = DialogResult.OK;
            };

            var closeButton = new NativeButton { Text = "Close", Width = 140, Height = 48, Margin = new Padding(4, 0, 4, 0) };
            BrandTheme.StyleGhostButton(closeButton);
            closeButton.Click += (s, e) => DialogResult = DialogResult.Cancel;

            buttons.Controls.Add(printButton);
            buttons.Controls.Add(returnButton);
            buttons.Controls.Add(closeButton);

            var gridCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(10) };
            gridCard.Controls.Add(grid);

            Controls.Add(gridCard);
            Controls.Add(totals);
            Controls.Add(buttons);
            Controls.Add(header);
        }
    }

    /// <summary>
    /// Return entry for one sale: editable return quantity per line
    /// (0 = keep), reason and refund method. The service prorates the
    /// actual refund and enforces return limits; EstimatedRefund here is
    /// only for the manager-approval label.
    /// </summary>
    public class SaleReturnDialog : AsyncFormBase
    {
        private readonly DataGridView _grid = NativeGridHelper.CreateListGrid();
        private readonly NativeTextEdit _reasonEdit = new();
        private readonly NativeComboBoxEdit _refundMethodCombo = new();
        private readonly IReadOnlyList<SaleDetail> _details;

        public List<SalesReturnLineRequest> Lines { get; private set; } = new();
        public string? Reason => string.IsNullOrWhiteSpace(_reasonEdit.Text) ? null : _reasonEdit.Text.Trim();
        public string RefundMethod => _refundMethodCombo.Text;
        public decimal EstimatedRefund { get; private set; }

        public SaleReturnDialog(
            Sale sale,
            IReadOnlyList<SaleDetail> details,
            IReadOnlyDictionary<int, string> productNames)
        {
            _details = details;
            Text = "Process Return";
            Size = new Size(820, 600);
            MinimumSize = new Size(700, 500);
            StartPosition = FormStartPosition.CenterParent;

            var invoice = string.IsNullOrWhiteSpace(sale.InvoiceNo) ? $"#{sale.Id}" : sale.InvoiceNo;
            var header = new NativeLabel
            {
                Text = $"{invoice}   •   {sale.SaleDate.ToLocalTime():yyyy-MM-dd HH:mm}   •   Total: {sale.TotalAmount:#,##0} Ks",
                Font = BrandTheme.HeadingFont,
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Top,
                Height = 52,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(14, 0, 14, 0)
            };

            _grid.ReadOnly = false;
            _grid.EditMode = DataGridViewEditMode.EditOnEnter;
            _grid.Columns.AddRange(new DataGridViewColumn[]
            {
                new DataGridViewTextBoxColumn { Name = "Product", HeaderText = "Product", Width = 300, ReadOnly = true },
                new DataGridViewTextBoxColumn { Name = "Qty", HeaderText = "Qty", Width = 80, ReadOnly = true },
                new DataGridViewTextBoxColumn { Name = "UnitPrice", HeaderText = "Unit Price", Width = 130, ReadOnly = true },
                new DataGridViewTextBoxColumn { Name = "ReturnQty", HeaderText = "Return Qty", Width = 140, ReadOnly = false }
            });
            foreach (var detail in details)
            {
                _grid.Rows.Add(
                    productNames.TryGetValue(detail.ProductId, out var name) ? name : $"#{detail.ProductId}",
                    detail.Quantity,
                    detail.UnitPrice.ToString("#,##0"),
                    0);
            }

            var form = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 128,
                ColumnCount = 4,
                RowCount = 2,
                Padding = new Padding(10, 6, 10, 6),
                BackColor = BrandTheme.Surface
            };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));

            form.Controls.Add(FieldLabel("Reason:"), 0, 0);
            _reasonEdit.Dock = DockStyle.Fill;
            _reasonEdit.Height = 48;
            BrandTheme.StyleInput(_reasonEdit);
            form.Controls.Add(_reasonEdit, 1, 0);

            form.Controls.Add(FieldLabel("Refund Method:"), 2, 0);
            _refundMethodCombo.Dock = DockStyle.Fill;
            _refundMethodCombo.Height = 48;
            _refundMethodCombo.Properties.TextEditStyle = NativeTextEditStyle.DisableTextEditor;
            _refundMethodCombo.Properties.Items.AddRange(new[] { "Cash", "Card", "StoreCredit" });
            _refundMethodCombo.SelectedIndex = 0;
            BrandTheme.StyleInput(_refundMethodCombo);
            form.Controls.Add(_refundMethodCombo, 3, 0);

            var okButton = new NativeButton { Text = "Process Return", Width = 220, Height = 48, Dock = DockStyle.Fill };
            BrandTheme.StyleWarningButton(okButton);
            okButton.Click += (s, e) => AcceptReturn();
            form.Controls.Add(okButton, 1, 1);

            var cancelButton = new NativeButton { Text = "Cancel", Width = 160, Height = 48, Dock = DockStyle.Fill };
            BrandTheme.StyleGhostButton(cancelButton);
            cancelButton.Click += (s, e) => DialogResult = DialogResult.Cancel;
            form.Controls.Add(cancelButton, 3, 1);

            var gridCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(10) };
            gridCard.Controls.Add(_grid);

            Controls.Add(gridCard);
            Controls.Add(form);
            Controls.Add(header);
        }

        private static NativeLabel FieldLabel(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            Font = new Font(BrandTheme.FontFamily, 10.5F, FontStyle.Bold),
            ForeColor = BrandTheme.Text,
            BackColor = BrandTheme.Surface,
            TextAlign = ContentAlignment.MiddleRight,
            Padding = new Padding(0, 0, 8, 0)
        };

        private void AcceptReturn()
        {
            _grid.EndEdit();
            var lines = new List<SalesReturnLineRequest>();
            decimal estimated = 0m;

            for (var i = 0; i < _details.Count && i < _grid.Rows.Count; i++)
            {
                var detail = _details[i];
                var raw = _grid.Rows[i].Cells["ReturnQty"].Value?.ToString();
                if (!int.TryParse(raw, out var qty) || qty < 0)
                {
                    ShowError("Return quantity must be a whole number (0 or more).");
                    return;
                }
                if (qty > detail.Quantity)
                {
                    ShowError($"Return quantity cannot exceed sold quantity ({detail.Quantity}).");
                    return;
                }
                if (qty == 0) continue;

                lines.Add(new SalesReturnLineRequest
                {
                    SaleDetailId = detail.Id,
                    ProductId = detail.ProductId,
                    Quantity = qty,
                    UnitPrice = detail.UnitPrice,
                    Reason = Reason
                });
                estimated += qty * detail.UnitPrice;
            }

            if (lines.Count == 0)
            {
                ShowError("Enter a return quantity for at least one item.");
                return;
            }

            Lines = lines;
            EstimatedRefund = estimated;
            DialogResult = DialogResult.OK;
        }
    }
}
