using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Commercial POS stock movements page: KPI header (movements,
    /// stock in, stock out, adjustments), type / period filters,
    /// coloured type badge (in green, out red, adjust amber, transfer
    /// blue), product and location names, signed quantity and reason.
    /// Before/after quantities are not stored on movement rows, so the
    /// signed quantity is shown instead of inventing balances.
    /// </summary>
    public partial class StockMovementsListPage : ListPage<StockMovement, IInventoryService>
    {
        private NativeComboBoxEdit _typeCombo = null!;
        private NativeComboBoxEdit _periodCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, string> _productNames = new();
        private Dictionary<int, string> _locationNames = new();
        private bool _suppressFilterEvents;

        public StockMovementsListPage(IInventoryService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Stock Movements";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _typeCombo = CommercialListUi.AddFilterCombo(bar, "Movement Type", 220,
                "All", "Stock In", "Stock Out", "Adjustment", "Transfer");
            _periodCombo = CommercialListUi.AddFilterCombo(bar, "Period", 200,
                "All", "Today", "This Week", "This Month");
            _typeCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _periodCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Movements", BrandTheme.Primary),
                ("Stock In", BrandTheme.Accent),
                ("Stock Out", BrandTheme.Danger),
                ("Adjustments", BrandTheme.Warning));

            _searchBox.Properties.NullValuePrompt = "🔍 Movement # / Product / Reason...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try
            {
                _typeCombo.SelectedIndex = 0;
                _periodCombo.SelectedIndex = 0;
            }
            finally { _suppressFilterEvents = false; }
            base.ClearFilters();
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("MovementNo", "Movement #", 150),
                CommercialListUi.TextColumn("MovementDate", "Date", 150),
                CommercialListUi.TextColumn("MovementType", "Type", 150),
                CommercialListUi.TextColumn("ProductId", "Product", 240),
                CommercialListUi.TextColumn("Quantity", "Quantity", 110),
                CommercialListUi.TextColumn("LocationId", "Location", 160),
                CommercialListUi.TextColumn("Reason", "Reason", 240),
                CommercialListUi.TextColumn("Status", "Status", 120)
            });
        }

        private static StockMovementType TypeOf(StockMovement movement)
        {
            try { return StockMovementTypeExtensions.FromDbString(movement.MovementType ?? string.Empty); }
            catch { return StockMovementType.Adjust; }
        }

        private static string TypeGroup(StockMovement movement) => TypeOf(movement) switch
        {
            StockMovementType.Opening or StockMovementType.Receive
                or StockMovementType.Purchase or StockMovementType.Return => "Stock In",
            StockMovementType.Issue or StockMovementType.Sale
                or StockMovementType.Damaged or StockMovementType.Lost
                or StockMovementType.Expired or StockMovementType.Assembly => "Stock Out",
            StockMovementType.TransferIn or StockMovementType.TransferOut => "Transfer",
            _ => "Adjustment"
        };

        private static int SignedQuantity(StockMovement movement)
        {
            var type = TypeOf(movement);
            var qty = Math.Abs(movement.Quantity);
            if (type.IsStockIncrease()) return qty;
            if (type.IsStockDecrease()) return -qty;
            return movement.Quantity;
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not StockMovement movement) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "MovementDate":
                    e.Value = movement.MovementDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "MovementType":
                    var group = TypeGroup(movement);
                    e.Value = FormLocalizer.Translate(group);
                    e.FormattingApplied = true;
                    switch (group)
                    {
                        case "Stock In":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                            break;
                        case "Stock Out":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                            break;
                        case "Transfer":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Accent, BrandTheme.PrimaryText);
                            break;
                        default:
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                            break;
                    }
                    break;
                case "ProductId":
                    e.Value = movement.ProductId is int pid
                        && _productNames.TryGetValue(pid, out var product)
                        ? product
                        : movement.ProductId is int raw ? $"#{raw}" : "—";
                    e.FormattingApplied = true;
                    break;
                case "Quantity":
                    var signed = SignedQuantity(movement);
                    e.Value = (signed > 0 ? "+" : string.Empty) + signed.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                        e.CellStyle.ForeColor = signed < 0 ? BrandTheme.DangerText : BrandTheme.PrimaryText;
                    }
                    break;
                case "LocationId":
                    var locationId = movement.LocationId ?? movement.ToLocationId ?? movement.FromLocationId;
                    e.Value = locationId is int lid
                        && _locationNames.TryGetValue(lid, out var location)
                        ? location
                        : locationId is int rawLoc ? $"#{rawLoc}" : "—";
                    e.FormattingApplied = true;
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(movement.Status ?? string.Empty);
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, movement.Status);
                    break;
            }
        }

        protected override async Task<IEnumerable<StockMovement>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetStockMovementsAsync(null, null, cancellationToken)).ToList();
            await LoadLookupsAsync(cancellationToken);

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(all.Count(m => TypeGroup(m) == "Stock In"));
                _kpiValues[2].Text = CommercialListUi.Count(all.Count(m => TypeGroup(m) == "Stock Out"));
                _kpiValues[3].Text = CommercialListUi.Count(all.Count(m => TypeGroup(m) == "Adjustment"));
            }

            IEnumerable<StockMovement> filtered = all;
            if (_typeCombo.Text != "All")
                filtered = filtered.Where(m => TypeGroup(m) == _typeCombo.Text);

            var today = DateTime.Today;
            filtered = _periodCombo.Text switch
            {
                "Today" => filtered.Where(m => m.MovementDate.ToLocalTime().Date == today),
                "This Week" => filtered.Where(m =>
                    m.MovementDate.ToLocalTime().Date >= today.AddDays(-(int)today.DayOfWeek)),
                "This Month" => filtered.Where(m =>
                    m.MovementDate.ToLocalTime().Date >= new DateTime(today.Year, today.Month, 1)),
                _ => filtered
            };
            return filtered.OrderByDescending(m => m.MovementDate).ToList();
        }

        private async Task LoadLookupsAsync(CancellationToken cancellationToken)
        {
            try
            {
                var productService = _serviceProvider.GetService<IProductService>();
                if (productService != null)
                {
                    var products = await productService.GetAllAsync(cancellationToken);
                    _productNames = products.ToDictionary(p => p.Id, p => p.Name);
                }
                var locationService = _serviceProvider.GetService<ILocationService>();
                if (locationService != null)
                {
                    var locations = await locationService.GetAllAsync(cancellationToken);
                    _locationNames = locations.ToDictionary(l => l.Id, l => l.Name);
                }
            }
            catch
            {
                // Names are display-only; never block the list.
            }
        }

        protected override IQueryable<StockMovement> ApplySearchFilter(
            IQueryable<StockMovement> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var kw = searchText.ToLowerInvariant();
            return query.Where(m =>
                (m.MovementNo ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                (m.Reason ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                ProductNameContains(m.ProductId, kw));
        }

        private bool ProductNameContains(int? productId, string keyword) =>
            productId is int id
            && _productNames.TryGetValue(id, out var name)
            && name.ToLowerInvariant().Contains(keyword);

        protected override async Task OnNewAsync()
        {
            using var form = CreateEditForm(new StockMovement());
            if (form.ShowDialog(this) == DialogResult.OK)
            {
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(StockMovement entity)
        {
            using var form = CreateEditForm(entity);
            if (form.ShowDialog(this) == DialogResult.OK)
            {
                await LoadAsync();
            }
        }

        private StockMovementEditForm CreateEditForm(StockMovement movement)
        {
            return new StockMovementEditForm(
                _serviceProvider.GetRequiredService<IInventoryService>(),
                _serviceProvider.GetRequiredService<IProductService>(),
                _serviceProvider.GetRequiredService<ICustomerService>(),
                _serviceProvider.GetRequiredService<ISupplierService>(),
                _serviceProvider.GetRequiredService<ILocationService>(),
                movement);
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteStockMovementAsync(id, cancellationToken);
        }
    }
}
