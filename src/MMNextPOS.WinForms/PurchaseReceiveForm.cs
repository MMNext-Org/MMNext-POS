using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Records cumulative received quantities for an Active or PartiallyReceived purchase.
    /// Inventory is posted only through IPurchaseService.ReceivePurchaseAsync.
    /// </summary>
    public sealed class PurchaseReceiveForm : AsyncFormBase
    {
        private readonly IPurchaseService _purchaseService;
        private readonly IProductService _productService;
        private readonly IUserSession _userSession;
        private Purchase _purchase;
        private readonly BindingList<PurchaseReceiveLine> _lines = new();
        private GridControl _detailsGrid = null!;
        private GridView _detailsView = null!;
        private SimpleButton _postButton = null!;
        private LabelControl _statusLabel = null!;
        private bool _isLoading;
        private bool _hasMissingProducts;

        public PurchaseReceiveForm(
            IPurchaseService purchaseService,
            IProductService productService,
            IUserSession userSession,
            Purchase purchase)
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
            _purchase = purchase ?? throw new ArgumentNullException(nameof(purchase));

            InitializeComponent();
            Shown += async (_, _) => await RunAsync(LoadLinesAsync);
        }

        public bool Updated { get; private set; }

        private void InitializeComponent()
        {
            Text = $"Receive Purchase - {_purchase.InvoiceNo}";
            Size = new System.Drawing.Size(1050, 680);
            MinimumSize = new System.Drawing.Size(850, 520);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;

            var heading = new LabelControl
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Padding = new Padding(8),
                Text = $"Purchase order: {_purchase.InvoiceNo}    Status: {_purchase.Status}"
            };

            _detailsGrid = new GridControl { Dock = DockStyle.Fill };
            _detailsView = new GridView(_detailsGrid)
            {
                OptionsBehavior = { ReadOnly = false },
                OptionsSelection = { MultiSelect = false },
                OptionsView = { ShowGroupPanel = false, EnableAppearanceEvenRow = true, EnableAppearanceOddRow = true },
                GridControl = _detailsGrid
            };
            _detailsGrid.MainView = _detailsView;
            _detailsGrid.ViewCollection.Add(_detailsView);

            var cumulativeQuantityEdit = new RepositoryItemSpinEdit
            {
                MinValue = 0,
                MaxValue = int.MaxValue,
                IsFloatValue = false
            };
            _detailsGrid.RepositoryItems.Add(cumulativeQuantityEdit);
            _detailsView.Columns.AddRange(new[]
            {
                new GridColumn { FieldName = nameof(PurchaseReceiveLine.ProductName), Caption = "Product", Width = 260, Visible = true, OptionsColumn = { ReadOnly = true } },
                new GridColumn { FieldName = nameof(PurchaseReceiveLine.Sku), Caption = "SKU", Width = 120, Visible = true, OptionsColumn = { ReadOnly = true } },
                new GridColumn { FieldName = nameof(PurchaseReceiveLine.OrderedQuantity), Caption = "Ordered", Width = 90, Visible = true, OptionsColumn = { ReadOnly = true } },
                new GridColumn { FieldName = nameof(PurchaseReceiveLine.AlreadyReceivedQuantity), Caption = "Already Received", Width = 125, Visible = true, OptionsColumn = { ReadOnly = true } },
                new GridColumn { FieldName = nameof(PurchaseReceiveLine.TargetReceivedQuantity), Caption = "New Cumulative Received", Width = 170, Visible = true, ColumnEdit = cumulativeQuantityEdit },
                new GridColumn { FieldName = nameof(PurchaseReceiveLine.StockOnHand), Caption = "Stock On Hand", Width = 115, Visible = true, OptionsColumn = { ReadOnly = true } }
            });
            _detailsView.CellValueChanged += (_, _) => UpdatePostButtonState();
            _detailsGrid.DataSource = _lines;

            _statusLabel = new LabelControl
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Padding = new Padding(8),
                Text = "Enter the cumulative quantity received for each purchase line."
            };

            _postButton = new SimpleButton
            {
                Text = "Post Receipt to Stock",
                Width = 180,
                Height = 34,
                Location = new System.Drawing.Point(8, 8),
                Enabled = false
            };
            _postButton.Click += async (_, _) => await RunAsync(PostReceiptAsync);

            var closeButton = new SimpleButton
            {
                Text = "Done",
                Width = 100,
                Height = 34,
                Dock = DockStyle.Right,
                DialogResult = DialogResult.OK
            };
            closeButton.Click += (_, _) => DialogResult = DialogResult.OK;

            var buttonPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                Height = 50,
                BorderStyle = BorderStyles.NoBorder
            };
            buttonPanel.Controls.Add(_postButton);
            buttonPanel.Controls.Add(closeButton);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(10)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            layout.Controls.Add(heading, 0, 0);
            layout.Controls.Add(_detailsGrid, 0, 1);
            layout.Controls.Add(_statusLabel, 0, 2);
            layout.Controls.Add(buttonPanel, 0, 3);
            Controls.Add(layout);
        }

        private async Task LoadLinesAsync(CancellationToken cancellationToken)
        {
            var details = await _purchaseService.GetPurchaseDetailsAsync(_purchase.Id, cancellationToken);
            var productIds = details.Select(detail => detail.ProductId).Distinct().ToList();
            var products = new Dictionary<int, Product>();
            foreach (var productId in productIds)
            {
                var product = await _productService.GetByIdAsync(productId, cancellationToken);
                if (product != null)
                {
                    products[productId] = product;
                }
            }

            _isLoading = true;
            _lines.Clear();
            _hasMissingProducts = false;
            foreach (var detail in details)
            {
                if (!products.TryGetValue(detail.ProductId, out var product))
                {
                    _hasMissingProducts = true;
                }

                _lines.Add(new PurchaseReceiveLine
                {
                    DetailId = detail.Id,
                    ProductId = detail.ProductId,
                    ProductName = product?.Name ?? $"Product #{detail.ProductId} (not found)",
                    Sku = product?.Sku ?? string.Empty,
                    OrderedQuantity = detail.Quantity,
                    AlreadyReceivedQuantity = detail.ReceivedQuantity,
                    TargetReceivedQuantity = detail.ReceivedQuantity,
                    StockOnHand = product?.StockQuantity ?? 0
                });
            }
            _isLoading = false;

            Text = $"Receive Purchase - {_purchase.InvoiceNo}";
            var statusText = $"Purchase order: {_purchase.InvoiceNo}    Status: {_purchase.Status}";
            if (Controls.OfType<TableLayoutPanel>().FirstOrDefault()?.GetControlFromPosition(0, 0) is LabelControl heading)
            {
                heading.Text = statusText;
            }

            if (details.Count == 0)
            {
                _statusLabel.Text = "This purchase has no product lines. Edit the order to add lines before receiving goods.";
            }
            else if (_hasMissingProducts)
            {
                _statusLabel.Text = "One or more products no longer exist. This purchase cannot be received until the product records are restored.";
            }
            else if (!PurchaseReceiptRules.IsReceivableStatus(_purchase.Status))
            {
                _statusLabel.Text = "Only Active and PartiallyReceived purchase orders can be received.";
            }
            else
            {
                _statusLabel.Text = "Enter cumulative quantities. Stock increases only by the newly received difference.";
            }

            _detailsView.RefreshData();
            UpdatePostButtonState();
        }

        private async Task PostReceiptAsync(CancellationToken cancellationToken)
        {
            _detailsView.CloseEditor();
            _detailsView.UpdateCurrentRow();

            var currentUser = _userSession.CurrentUser;
            if (!_userSession.IsAuthenticated || currentUser == null || currentUser.Id <= 0)
            {
                ShowError("A signed-in user is required to record a purchase receipt.");
                return;
            }

            if (!_userSession.HasRole("Admin") && !_userSession.HasRole("Manager"))
            {
                ShowError("Only the existing Admin or Manager purchase-page roles can receive goods.");
                return;
            }

            if (!PurchaseReceiptRules.IsReceivableStatus(_purchase.Status))
            {
                ShowError("Only Active and PartiallyReceived purchase orders can be received.");
                return;
            }

            if (_lines.Count == 0 || _hasMissingProducts)
            {
                ShowError("This purchase has no valid product lines to receive.");
                return;
            }

            foreach (var line in _lines)
            {
                if (!PurchaseReceiptRules.IsValidCumulativeQuantity(
                    line.TargetReceivedQuantity, line.AlreadyReceivedQuantity, line.OrderedQuantity))
                {
                    ShowError($"Received quantity for {line.ProductName} must be between {line.AlreadyReceivedQuantity} and {line.OrderedQuantity}.");
                    return;
                }
            }

            if (_lines.All(line => line.TargetReceivedQuantity == line.AlreadyReceivedQuantity))
            {
                ShowInfo("No new quantities were entered; stock was not changed.");
                return;
            }

            if (!ShowConfirm(
                "Post the newly received quantities to stock? This records only the difference from quantities already received.",
                "Confirm Purchase Receipt"))
            {
                return;
            }

            _purchase = await _purchaseService.ReceivePurchaseAsync(
                _purchase.Id,
                currentUser.Id,
                _lines.Select(line => (line.DetailId, line.TargetReceivedQuantity)).ToList(),
                cancellationToken);
            Updated = true;

            await LoadLinesAsync(cancellationToken);
            ShowInfo($"Receipt recorded for {_purchase.InvoiceNo}. The order and current stock quantities have been refreshed.");
        }

        private void UpdatePostButtonState()
        {
            if (_postButton == null || _isLoading) return;
            var invalidLine = _lines.FirstOrDefault(line => !PurchaseReceiptRules.IsValidCumulativeQuantity(
                line.TargetReceivedQuantity, line.AlreadyReceivedQuantity, line.OrderedQuantity));
            if (invalidLine != null)
            {
                _statusLabel.Text = $"For {invalidLine.ProductName}, cumulative received must be between {invalidLine.AlreadyReceivedQuantity} and {invalidLine.OrderedQuantity}.";
            }
            else if (_lines.Count > 0 && !_hasMissingProducts && PurchaseReceiptRules.IsReceivableStatus(_purchase.Status))
            {
                _statusLabel.Text = "Enter cumulative quantities. Stock increases only by the newly received difference.";
            }
            _postButton.Enabled = _userSession.IsAuthenticated
                && _userSession.CurrentUser?.Id > 0
                && (_userSession.HasRole("Admin") || _userSession.HasRole("Manager"))
                && PurchaseReceiptRules.IsReceivableStatus(_purchase.Status)
                && _lines.Count > 0
                && !_hasMissingProducts
                && _lines.All(line => PurchaseReceiptRules.IsValidCumulativeQuantity(
                    line.TargetReceivedQuantity, line.AlreadyReceivedQuantity, line.OrderedQuantity))
                && _lines.Any(line => line.TargetReceivedQuantity != line.AlreadyReceivedQuantity);
        }

        private sealed class PurchaseReceiveLine
        {
            public int DetailId { get; set; }
            public int ProductId { get; set; }
            public string ProductName { get; set; } = string.Empty;
            public string Sku { get; set; } = string.Empty;
            public int OrderedQuantity { get; set; }
            public int AlreadyReceivedQuantity { get; set; }
            public int TargetReceivedQuantity { get; set; }
            public int StockOnHand { get; set; }
        }
    }
}
