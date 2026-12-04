using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Read-only view of a saved sale draft and its persisted line details.
    /// </summary>
    public class LiveSaleForm : AsyncFormBase
    {
        private readonly SaleTemp _currentDraft;
        private readonly ISaleTempDetailService _saleTempDetailService;
        private readonly IProductService _productService;
        private LabelControl _customerNameLabel = null!;
        private DevExpress.XtraGrid.GridControl _detailsGrid = null!;
        private GridView _detailsView = null!;
        private LabelControl _totalLabel = null!;
        private readonly BindingList<SaleDetailViewModel> _lineItems = new();
        private List<Product> _allProducts = new();

        public LiveSaleForm(
            SaleTemp draft,
            ISaleTempDetailService saleTempDetailService,
            IProductService productService)
        {
            _currentDraft = draft ?? throw new ArgumentNullException(nameof(draft));
            _saleTempDetailService = saleTempDetailService ?? throw new ArgumentNullException(nameof(saleTempDetailService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));

            InitializeComponent();
            Load += async (s, e) => await LoadDraftAsync();
        }

        private void InitializeComponent()
        {
            Text = $"Sale Draft #{_currentDraft.Id} — Read Only";
            Size = new Size(1000, 680);
            MinimumSize = new Size(850, 560);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            KeyPreview = true;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(10)
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));

            var headerPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyles.NoBorder
            };
            headerPanel.Controls.Add(new LabelControl
            {
                Text = "Customer:",
                Location = new Point(10, 15),
                AutoSizeMode = LabelAutoSizeMode.None,
                Size = new Size(80, 25)
            });
            _customerNameLabel = new LabelControl
            {
                Text = !string.IsNullOrWhiteSpace(_currentDraft.CustomerName)
                    ? _currentDraft.CustomerName
                    : _currentDraft.CustomerId.HasValue ? $"Customer #{_currentDraft.CustomerId.Value}" : "Walk-in",
                Location = new Point(95, 15),
                AutoSizeMode = LabelAutoSizeMode.None,
                Size = new Size(430, 25)
            };
            headerPanel.Controls.Add(_customerNameLabel);
            headerPanel.Controls.Add(new LabelControl
            {
                Text = $"Status: {_currentDraft.Status}",
                Location = new Point(550, 15),
                AutoSizeMode = LabelAutoSizeMode.None,
                Size = new Size(250, 25)
            });

            _detailsGrid = new DevExpress.XtraGrid.GridControl
            {
                Dock = DockStyle.Fill
            };
            _detailsView = new GridView(_detailsGrid)
            {
                OptionsBehavior = { ReadOnly = true, Editable = false },
                OptionsSelection = { MultiSelect = false },
                OptionsView = { ShowGroupPanel = false, EnableAppearanceEvenRow = true, EnableAppearanceOddRow = true },
                GridControl = _detailsGrid
            };
            _detailsGrid.MainView = _detailsView;
            _detailsGrid.ViewCollection.Add(_detailsView);
            _detailsView.Columns.AddRange(new[]
            {
                CreateReadOnlyColumn("ProductName", "Product", 250),
                CreateReadOnlyColumn("Sku", "SKU", 100),
                CreateReadOnlyColumn("Quantity", "Qty", 70),
                CreateMoneyColumn("UnitPrice", "Unit Price", 100),
                CreateMoneyColumn("DiscountAmount", "Discount", 100),
                CreateMoneyColumn("TaxAmount", "Tax", 100),
                CreateMoneyColumn("LineTotal", "Line Total", 120)
            });
            _detailsGrid.DataSource = _lineItems;

            _totalLabel = new LabelControl
            {
                Text = BuildFinancialSummary(_currentDraft),
                Appearance = { Font = new Font("Segoe UI", 12, FontStyle.Bold), ForeColor = Color.DarkGreen },
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Location = new Point(10, 10),
                Size = new Size(900, 35)
            };

            var buttonPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyles.NoBorder
            };
            var closeButton = new SimpleButton
            {
                Text = "Close",
                Location = new Point(10, 12),
                Width = 100,
                Height = 35
            };
            closeButton.Click += (s, e) => DialogResult = DialogResult.Cancel;
            buttonPanel.Controls.Add(closeButton);

            mainLayout.Controls.Add(headerPanel, 0, 0);
            mainLayout.Controls.Add(_detailsGrid, 0, 1);
            mainLayout.Controls.Add(_totalLabel, 0, 2);
            mainLayout.Controls.Add(buttonPanel, 0, 3);
            Controls.Add(mainLayout);
        }

        private static GridColumn CreateReadOnlyColumn(string fieldName, string caption, int width)
        {
            return new GridColumn
            {
                FieldName = fieldName,
                Caption = caption,
                Width = width,
                Visible = true,
                OptionsColumn = { ReadOnly = true }
            };
        }

        private static GridColumn CreateMoneyColumn(string fieldName, string caption, int width)
        {
            var column = CreateReadOnlyColumn(fieldName, caption, width);
            column.DisplayFormat.FormatString = "c2";
            column.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            return column;
        }

        private static string BuildFinancialSummary(SaleTemp draft)
        {
            return $"Subtotal: {draft.TotalAmount:C2}    Discount: {draft.DiscountAmount:C2}    Tax: {draft.TaxAmount:C2}    Draft total: {draft.NetAmount:C2}";
        }

        private async Task LoadDraftAsync()
        {
            try
            {
                SetWaitCursor(true);
                _allProducts = (await _productService.GetAllAsync(CancellationToken)).ToList();
                var details = await _saleTempDetailService.GetBySaleTempIdAsync(_currentDraft.Id, CancellationToken);
                var productsById = _allProducts
                    .GroupBy(product => product.Id)
                    .ToDictionary(group => group.Key, group => group.First());

                _lineItems.Clear();
                foreach (var detail in details)
                {
                    productsById.TryGetValue(detail.ProductId, out var product);
                    _lineItems.Add(new SaleDetailViewModel
                    {
                        ProductId = detail.ProductId,
                        ProductName = product?.Name ?? $"Unavailable product #{detail.ProductId}",
                        Sku = product?.Sku ?? string.Empty,
                        Quantity = detail.Quantity,
                        UnitPrice = detail.UnitPrice,
                        DiscountAmount = detail.DiscountAmount,
                        TaxAmount = detail.TaxAmount,
                        LineTotal = detail.LineTotal
                    });
                }

                _detailsGrid.RefreshDataSource();
                _detailsView.BestFitColumns();
            }
            catch (OperationCanceledException) when (CancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load sale draft: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private sealed class SaleDetailViewModel
        {
            public int ProductId { get; set; }
            public string ProductName { get; set; } = string.Empty;
            public string Sku { get; set; } = string.Empty;
            public int Quantity { get; set; }
            public decimal UnitPrice { get; set; }
            public decimal DiscountAmount { get; set; }
            public decimal TaxAmount { get; set; }
            public decimal LineTotal { get; set; }
        }
    }
}
