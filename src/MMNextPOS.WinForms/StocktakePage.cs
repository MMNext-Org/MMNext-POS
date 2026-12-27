using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Stocktake counting screen (POS standard): start a physical count
    /// (blind count hides expected quantities), scan/type counts per
    /// product, save progress, then complete — variance/shrinkage valued at
    /// cost by StocktakeService, large variances need manager approval
    /// before stock is adjusted.
    /// </summary>
    public sealed class StocktakePage : AsyncFormBase
    {
        private readonly IProductService _productService;
        private readonly IStocktakeRepository _stocktakeRepo;
        private readonly IStocktakeLineRepository _lineRepo;
        private readonly IStocktakeService _stocktakeService;
        private readonly IProductRepository _productRepo;
        private readonly IProductLocationStockRepository? _locationStockRepo;
        private readonly IUserSession _userSession;
        private readonly IServiceProvider _serviceProvider;

        private Stocktake? _stocktake;
        private List<CountRow> _allRows = new();
        private bool _loaded;

        private NativeLabel _statusLabel = null!;
        private NativeCheckEdit _blindCheck = null!;
        private NativeButton _startButton = null!;
        private NativeTextEdit _scanEdit = null!;
        private NativeTextEdit _filterEdit = null!;
        private DataGridView _grid = null!;
        private NativeLabel _summaryLabel = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private NativeButton _saveButton = null!;
        private NativeButton _completeButton = null!;
        private NativeButton _cancelButton = null!;

        private sealed class CountRow
        {
            public int LineId { get; set; }
            public int ProductId { get; set; }
            public string ProductName { get; set; } = string.Empty;
            public string Sku { get; set; } = string.Empty;
            public string Barcode { get; set; } = string.Empty;
            public int ExpectedQuantity { get; set; }
            public int? CountedQuantity { get; set; }
            public decimal UnitCost { get; set; }
            public int VarianceQuantity => (CountedQuantity ?? ExpectedQuantity) - ExpectedQuantity;
            public decimal VarianceValue => VarianceQuantity * UnitCost;

            public StocktakeLine ToLine(int stocktakeId) => new()
            {
                Id = LineId,
                StocktakeId = stocktakeId,
                ProductId = ProductId,
                ExpectedQuantity = ExpectedQuantity,
                CountedQuantity = CountedQuantity,
                UnitCost = UnitCost
            };
        }

        public StocktakePage(
            IProductService productService,
            IStocktakeRepository stocktakeRepo,
            IStocktakeLineRepository lineRepo,
            IStocktakeService stocktakeService,
            IProductRepository productRepo,
            IUserSession userSession,
            IServiceProvider serviceProvider,
            IProductLocationStockRepository? locationStockRepo = null)
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _stocktakeRepo = stocktakeRepo ?? throw new ArgumentNullException(nameof(stocktakeRepo));
            _lineRepo = lineRepo ?? throw new ArgumentNullException(nameof(lineRepo));
            _stocktakeService = stocktakeService ?? throw new ArgumentNullException(nameof(stocktakeService));
            _productRepo = productRepo ?? throw new ArgumentNullException(nameof(productRepo));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
            _locationStockRepo = locationStockRepo;

            InitializeComponent();
            Load += async (s, e) => await ResumeOpenStocktakeAsync();
            VisibleChanged += async (s, e) =>
            {
                if (Visible && _loaded && _stocktake == null) await ResumeOpenStocktakeAsync();
            };
        }

        private void InitializeComponent()
        {
            Text = "Stocktake";
            BackColor = BrandTheme.Cream;
            ForeColor = BrandTheme.Text;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                Padding = new Padding(16, 14, 16, 10)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));   // header
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));   // start / scan / filter
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));  // KPI strip
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // grid
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));   // summary
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));   // buttons

            var header = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(16, 8, 16, 8) };
            var headerLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 6));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            headerLayout.Controls.Add(new NativeLabel
            {
                Text = "Stocktake — ပစ္စည်းစာရင်းကောက် (Physical Count)",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.PrimaryText },
                Font = BrandTheme.HeadingFont
            }, 0, 0);
            headerLayout.Controls.Add(BrandTheme.CreateAccentBar(), 0, 1);
            _statusLabel = new NativeLabel
            {
                Text = "Loading…",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.MutedText },
                Font = BrandTheme.BodyFont
            };
            headerLayout.Controls.Add(_statusLabel, 0, 2);
            header.Controls.Add(headerLayout);
            layout.Controls.Add(header, 0, 0);

            var toolbar = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(12, 8, 12, 8) };
            var toolGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1 };
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            toolGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            _startButton = new NativeButton
            {
                Text = "Start New Stocktake",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 8, 2),
                Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold)
            };
            BrandTheme.StylePrimaryButton(_startButton);
            _startButton.Click += async (s, e) => await StartStocktakeAsync();
            toolGrid.Controls.Add(_startButton, 0, 0);
            _blindCheck = new NativeCheckEdit
            {
                Text = "Blind count",
                Checked = true,
                Dock = DockStyle.Fill,
                BackColor = BrandTheme.Surface,
                ForeColor = BrandTheme.Text,
                Font = BrandTheme.BodyFont,
                ToolTip = "Hide expected quantities while counting"
            };
            _blindCheck.CheckedChanged += (s, e) => ApplyBlindVisibility();
            toolGrid.Controls.Add(_blindCheck, 1, 0);
            _scanEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 8, 2),
                Properties = { NullValuePrompt = "Scan barcode / SKU + Enter = count +1", NullValuePromptShowForEmptyValue = true }
            };
            BrandTheme.StyleInput(_scanEdit);
            _scanEdit.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    ScanCount();
                }
            };
            toolGrid.Controls.Add(_scanEdit, 2, 0);
            _filterEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 8, 2),
                Properties = { NullValuePrompt = "Filter by name / SKU…", NullValuePromptShowForEmptyValue = true }
            };
            BrandTheme.StyleInput(_filterEdit);
            _filterEdit.TextChanged += (s, e) => BindGrid();
            toolGrid.Controls.Add(_filterEdit, 3, 0);
            var refresh = new NativeButton { Text = "Refresh", Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2) };
            BrandTheme.StyleGhostButton(refresh);
            refresh.Click += async (s, e) => await ResumeOpenStocktakeAsync(force: true);
            toolGrid.Controls.Add(refresh, 4, 0);
            toolbar.Controls.Add(toolGrid);
            layout.Controls.Add(toolbar, 0, 1);

            var kpiStrip = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                BackColor = BrandTheme.Cream,
                Margin = new Padding(0, 0, 0, 8),
                Padding = new Padding(2)
            };
            var kpiCards = new (string Title, Color Accent)[]
            {
                ("Counted Lines", BrandTheme.Primary),
                ("Variance Lines", BrandTheme.Warning),
                ("Variance Value", BrandTheme.Accent),
                ("Shrinkage", BrandTheme.Danger)
            };
            _kpiValues = new NativeLabel[kpiCards.Length];
            for (var i = 0; i < kpiCards.Length; i++)
            {
                kpiStrip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
                var card = BrandTheme.CreateKpiCard(kpiCards[i].Title, kpiCards[i].Accent, out var valueLabel);
                valueLabel.Font = new Font(BrandTheme.FontFamily, 16F, FontStyle.Bold);
                valueLabel.Text = "—";
                _kpiValues[i] = valueLabel;
                kpiStrip.Controls.Add(card, i, 0);
            }
            layout.Controls.Add(kpiStrip, 0, 2);

            _grid = NativeGridHelper.CreateEditableGrid();
            _grid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("ProductName", "Product", 300),
                NativeGridHelper.TextColumn("Sku", "SKU", 130),
                NativeGridHelper.TextColumn("ExpectedQuantity", "Expected", 100),
                NativeGridHelper.MakeEditable(NativeGridHelper.TextColumn("CountedQuantity", "Counted", 110)),
                NativeGridHelper.TextColumn("VarianceQuantity", "Variance Qty", 110),
                NativeGridHelper.TextColumn("UnitCost", "Unit Cost", 110, "n0"),
                NativeGridHelper.TextColumn("VarianceValue", "Variance Value", 140, "n0")
            });
            _grid.CellValueChanged += (s, e) =>
            {
                if (e.RowIndex >= 0) _grid.InvalidateRow(e.RowIndex);
                RefreshSummary();
            };
            _grid.DataError += (s, e) => e.ThrowException = false;
            layout.Controls.Add(_grid, 0, 3);

            _summaryLabel = new NativeLabel
            {
                Text = string.Empty,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Cream,
                Appearance = { ForeColor = BrandTheme.PrimaryText },
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold),
                Padding = new Padding(4, 8, 0, 0)
            };
            layout.Controls.Add(_summaryLabel, 0, 4);

            var buttons = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34F));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28F));
            _saveButton = new NativeButton
            {
                Text = "Save Counts",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 8, 8, 0),
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold)
            };
            BrandTheme.StyleSecondaryButton(_saveButton);
            _saveButton.Click += async (s, e) => await SaveCountsAsync(showMessage: true);
            _completeButton = new NativeButton
            {
                Text = "Complete & Adjust Stock",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 8, 8, 0),
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold)
            };
            BrandTheme.StylePrimaryButton(_completeButton);
            _completeButton.Click += async (s, e) => await CompleteStocktakeAsync();
            _cancelButton = new NativeButton
            {
                Text = "Cancel Stocktake",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 8, 0, 0)
            };
            BrandTheme.StyleDangerOutlineButton(_cancelButton);
            _cancelButton.Click += async (s, e) => await CancelStocktakeAsync();
            buttons.Controls.Add(_saveButton, 0, 0);
            buttons.Controls.Add(_completeButton, 1, 0);
            buttons.Controls.Add(_cancelButton, 2, 0);
            layout.Controls.Add(buttons, 0, 5);

            Controls.Add(layout);
            SetCountingEnabled(false);
        }

        private void SetCountingEnabled(bool counting)
        {
            _startButton.Enabled = !counting;
            _blindCheck.Enabled = !counting;
            _scanEdit.Enabled = counting;
            _saveButton.Enabled = counting;
            _completeButton.Enabled = counting;
            _cancelButton.Enabled = counting;
            _grid.ReadOnly = !counting;
        }

        private void ApplyBlindVisibility()
        {
            var blind = _stocktake?.BlindCount ?? _blindCheck.Checked;
            foreach (DataGridViewColumn column in _grid.Columns)
            {
                if (column.DataPropertyName is "ExpectedQuantity" or "VarianceQuantity" or "VarianceValue")
                    column.Visible = !blind;
            }
        }

        private async Task ResumeOpenStocktakeAsync(bool force = false)
        {
            if (_stocktake != null && !force) return;
            try
            {
                SetWaitCursor(true);
                var sessions = await _stocktakeRepo.GetAllAsync(CancellationToken);
                var open = sessions
                    .Where(s => s.Status is "Counting" or "PendingApproval")
                    .OrderByDescending(s => s.StartedAt)
                    .FirstOrDefault();
                _loaded = true;
                if (open == null)
                {
                    _stocktake = null;
                    _allRows = new List<CountRow>();
                    BindGrid();
                    _statusLabel.Text = FormLocalizer.TranslateMessage("No stocktake in progress. Start a new count — expected quantities snapshot current stock.");
                    SetCountingEnabled(false);
                    RefreshSummary();
                    return;
                }

                _stocktake = open;
                _blindCheck.Checked = open.BlindCount;
                var lines = (await _lineRepo.GetAllAsync(CancellationToken))
                    .Where(l => l.StocktakeId == open.Id).ToList();
                var products = (await _productService.GetAllAsync(CancellationToken))
                    .ToDictionary(p => p.Id);
                _allRows = lines.Select(l => new CountRow
                {
                    LineId = l.Id,
                    ProductId = l.ProductId,
                    ProductName = products.TryGetValue(l.ProductId, out var p) ? p.Name : $"Product #{l.ProductId}",
                    Sku = p?.Sku ?? string.Empty,
                    Barcode = p?.Barcode ?? string.Empty,
                    ExpectedQuantity = l.ExpectedQuantity,
                    CountedQuantity = l.CountedQuantity,
                    UnitCost = l.UnitCost
                }).OrderBy(r => r.ProductName).ToList();
                BindGrid();
                ApplyBlindVisibility();
                _statusLabel.Text =
                    $"Stocktake #{open.Id} in progress since {open.StartedAt.ToLocalTime():yyyy-MM-dd HH:mm} " +
                    $"({(open.BlindCount ? "blind" : "open")} count, {_allRows.Count} products).";
                SetCountingEnabled(true);
                RefreshSummary();
            }
            catch (Exception ex)
            {
                _statusLabel.Text = FormLocalizer.TranslateMessage($"Failed to load stocktake: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task StartStocktakeAsync()
        {
            try
            {
                SetWaitCursor(true);
                var products = (await _productService.GetAllAsync(CancellationToken))
                    .Where(p => p.IsActive).OrderBy(p => p.Name).ToList();
                if (products.Count == 0)
                {
                    ShowInfo("No active products to count.");
                    return;
                }
                var stocktake = new Stocktake
                {
                    LocationId = _userSession.CurrentUser?.LocationId,
                    StartedAt = DateTime.UtcNow,
                    Status = "Counting",
                    BlindCount = _blindCheck.Checked,
                    CreatedBy = _userSession.CurrentUser?.Id
                };
                _stocktake = await _stocktakeRepo.AddAsync(stocktake, CancellationToken);
                _allRows = new List<CountRow>();
                foreach (var product in products)
                {
                    var line = await _lineRepo.AddAsync(new StocktakeLine
                    {
                        StocktakeId = _stocktake.Id,
                        ProductId = product.Id,
                        ExpectedQuantity = product.StockQuantity,
                        CountedQuantity = null,
                        UnitCost = product.CostPrice ?? 0m,
                        CreatedBy = _userSession.CurrentUser?.Id
                    }, CancellationToken);
                    _allRows.Add(new CountRow
                    {
                        LineId = line.Id,
                        ProductId = product.Id,
                        ProductName = product.Name,
                        Sku = product.Sku ?? string.Empty,
                        Barcode = product.Barcode ?? string.Empty,
                        ExpectedQuantity = product.StockQuantity,
                        CountedQuantity = null,
                        UnitCost = product.CostPrice ?? 0m
                    });
                }
                BindGrid();
                ApplyBlindVisibility();
                _statusLabel.Text =
                    $"Stocktake #{_stocktake.Id} started ({(_stocktake.BlindCount ? "blind" : "open")} count, {_allRows.Count} products). " +
                    "Type counted quantities or scan barcodes, then Save Counts.";
                SetCountingEnabled(true);
                RefreshSummary();
                await AuditAsync("Stocktake", _stocktake.Id, "Start",
                    $"Stocktake #{_stocktake.Id} started with {_allRows.Count} lines (blind={_stocktake.BlindCount})");
            }
            catch (Exception ex)
            {
                ShowError($"Failed to start stocktake: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private void BindGrid()
        {
            var filter = _filterEdit?.Text?.Trim() ?? string.Empty;
            var rows = string.IsNullOrEmpty(filter)
                ? _allRows
                : _allRows.Where(r =>
                    r.ProductName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    r.Sku.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    r.Barcode.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
            _grid.DataSource = new BindingList<CountRow>(rows);
        }

        private void ScanCount()
        {
            var code = _scanEdit.Text?.Trim() ?? string.Empty;
            if (code.Length == 0 || _stocktake == null) return;
            var row = _allRows.FirstOrDefault(r =>
                string.Equals(r.Barcode, code, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(r.Sku, code, StringComparison.OrdinalIgnoreCase));
            if (row == null)
            {
                ShowInfo($"No product in this stocktake matches '{code}'.");
                return;
            }
            row.CountedQuantity = (row.CountedQuantity ?? 0) + 1;
            _scanEdit.Text = string.Empty;
            _grid.Refresh();
            RefreshSummary();
            _scanEdit.Focus();
        }

        private StocktakeSummary CurrentSummary()
            => _stocktakeService.Summarize(
                _allRows.Select(r => r.ToLine(_stocktake?.Id ?? 0)).ToList());

        private void RefreshSummary()
        {
            if (_summaryLabel == null) return;
            if (_stocktake == null || _allRows.Count == 0)
            {
                _summaryLabel.Text = string.Empty;
                foreach (var kpi in _kpiValues) kpi.Text = "—";
                return;
            }
            var s = CurrentSummary();
            var blind = _stocktake.BlindCount;
            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = $"{s.CountedLines:#,##0} / {s.LineCount:#,##0}";
                // Blind count hides variance until the count is complete.
                _kpiValues[1].Text = blind ? "—" : s.VarianceLines.ToString("#,##0");
                _kpiValues[2].Text = blind ? "—" : CommercialListUi.Money(s.TotalVarianceValue);
                _kpiValues[3].Text = blind ? "—" : CommercialListUi.Money(s.ShrinkageValue);
            }
            _summaryLabel.Text = blind
                ? $"Counted {s.CountedLines} / {s.LineCount} lines"
                : $"Counted {s.CountedLines} / {s.LineCount} lines · Variance lines {s.VarianceLines} · " +
                  $"Variance value {s.TotalVarianceValue:N0} Ks · Shrinkage {s.ShrinkageValue:N0} Ks" +
                  (s.RequiresManagerApproval ? " · Manager approval required" : string.Empty);
        }

        private async Task<bool> SaveCountsAsync(bool showMessage)
        {
            if (_stocktake == null) return false;
            try
            {
                SetWaitCursor(true);
                _grid.EndEdit();
                foreach (var row in _allRows)
                {
                    if (row.CountedQuantity.HasValue && row.CountedQuantity.Value < 0)
                        row.CountedQuantity = 0;
                    var line = row.ToLine(_stocktake.Id);
                    line.UpdatedBy = _userSession.CurrentUser?.Id;
                    await _lineRepo.UpdateAsync(line, CancellationToken);
                }
                if (showMessage) ShowInfo("Counts saved. You can leave and resume this stocktake later.");
                return true;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to save counts: {ex.Message}");
                return false;
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task CompleteStocktakeAsync()
        {
            if (_stocktake == null) return;
            _grid.EndEdit();
            var summary = CurrentSummary();
            if (summary.CountedLines < summary.LineCount)
            {
                ShowError(
                    $"{summary.LineCount - summary.CountedLines} line(s) are not counted yet. " +
                    "Count every line (enter 0 when the shelf is empty) before completing.");
                return;
            }

            if (!ShowConfirm(
                    $"Complete stocktake #{_stocktake.Id}?\n\n" +
                    $"Variance lines: {summary.VarianceLines}\n" +
                    $"Variance value: {summary.TotalVarianceValue:N0} Ks\n" +
                    $"Shrinkage: {summary.ShrinkageValue:N0} Ks\n\n" +
                    "Stock quantities will be adjusted to the counted amounts.",
                    "Complete Stocktake"))
                return;

            int? approvedBy = _userSession.CurrentUser?.Id;
            if (summary.RequiresManagerApproval)
            {
                var (allowed, approver) = await PosUiGuard.EnsurePermissionAsync(
                    this, _serviceProvider, PosPermissions.StocktakeApprove,
                    $"Approve stocktake #{_stocktake.Id} variance {summary.TotalVarianceValue:N0} Ks");
                if (!allowed) return;
                approvedBy = approver?.Id ?? approvedBy;
                _stocktake.Status = "PendingApproval";
                await _stocktakeRepo.UpdateAsync(_stocktake, CancellationToken);
            }

            try
            {
                SetWaitCursor(true);
                if (!await SaveCountsAsync(showMessage: false)) return;

                var userId = _userSession.CurrentUser?.Id ?? 0;
                var locationId = _stocktake.LocationId ?? _userSession.CurrentUser?.LocationId
                    ?? SalesService.DefaultStockLocationId;
                var locationWarnings = 0;
                foreach (var (productId, delta) in summary.Adjustments)
                {
                    await _productRepo.AdjustStockAsync(
                        productId, delta, $"Stocktake #{_stocktake.Id} adjustment", userId, CancellationToken);
                    if (_locationStockRepo != null)
                    {
                        // Per-location balance follows the count only where
                        // the product is tracked at that location.
                        var tracked = await _locationStockRepo.GetQuantityAsync(
                            productId, locationId, CancellationToken);
                        if (tracked.HasValue)
                        {
                            var ok = await _locationStockRepo.TryAdjustAsync(
                                productId, locationId, delta, CancellationToken);
                            if (!ok) locationWarnings++;
                        }
                    }
                }

                _stocktake.Status = "Completed";
                _stocktake.CompletedAt = DateTime.UtcNow;
                _stocktake.TotalVarianceValue = summary.TotalVarianceValue;
                _stocktake.ApprovedByUserId = summary.RequiresManagerApproval ? approvedBy : null;
                _stocktake.UpdatedBy = userId;
                await _stocktakeRepo.UpdateAsync(_stocktake, CancellationToken);
                await AuditAsync("Stocktake", _stocktake.Id, "Complete",
                    $"Stocktake #{_stocktake.Id} completed: {summary.Adjustments.Count} adjustments, " +
                    $"variance {summary.TotalVarianceValue:N0} Ks, shrinkage {summary.ShrinkageValue:N0} Ks");

                ShowInfo(
                    $"Stocktake #{_stocktake.Id} completed. {summary.Adjustments.Count} product(s) adjusted.\n" +
                    $"Variance value {summary.TotalVarianceValue:N0} Ks · Shrinkage {summary.ShrinkageValue:N0} Ks." +
                    (locationWarnings > 0
                        ? $"\nNote: {locationWarnings} location balance(s) could not follow the adjustment (would go below zero) — check per-location stock."
                        : string.Empty));
                _stocktake = null;
                _allRows = new List<CountRow>();
                BindGrid();
                SetCountingEnabled(false);
                _statusLabel.Text = FormLocalizer.TranslateMessage("Stocktake completed. Start a new count when ready.");
                RefreshSummary();
            }
            catch (Exception ex)
            {
                ShowError($"Failed to complete stocktake: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task CancelStocktakeAsync()
        {
            if (_stocktake == null) return;
            if (!ShowConfirm($"Cancel stocktake #{_stocktake.Id}? Counts will be discarded, stock is not adjusted.",
                    "Cancel Stocktake"))
                return;
            try
            {
                _stocktake.Status = "Cancelled";
                _stocktake.CompletedAt = DateTime.UtcNow;
                _stocktake.UpdatedBy = _userSession.CurrentUser?.Id;
                await _stocktakeRepo.UpdateAsync(_stocktake, CancellationToken);
                await AuditAsync("Stocktake", _stocktake.Id, "Cancel", $"Stocktake #{_stocktake.Id} cancelled");
                _stocktake = null;
                _allRows = new List<CountRow>();
                BindGrid();
                SetCountingEnabled(false);
                _statusLabel.Text = FormLocalizer.TranslateMessage("Stocktake cancelled. Start a new count when ready.");
                RefreshSummary();
            }
            catch (Exception ex)
            {
                ShowError($"Failed to cancel stocktake: {ex.Message}");
            }
        }

        private async Task AuditAsync(string entity, int entityId, string action, string description)
        {
            try
            {
                var audit = _serviceProvider.GetService<IAuditService>();
                if (audit != null)
                {
                    await audit.LogAsync(entity, entityId, action, null, null,
                        _userSession.CurrentUser?.Id, _userSession.CurrentUser?.Username,
                        description, CancellationToken);
                }
            }
            catch
            {
                // Best-effort; the stocktake write already succeeded.
            }
        }
    }
}
