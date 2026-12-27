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
    /// Commercial POS serial-number register (read-mostly): KPI header
    /// (total serials, in stock, sold, warranty expiring soon), status
    /// filter, product and location names (not raw IDs), coloured
    /// status badge (in stock / sold / damaged / ...), warranty expiry
    /// warning and serial search. Serials are created and moved through
    /// stock movements, receipts, transfers and warranty workflows —
    /// never CRUD here.
    /// </summary>
    public partial class SerialNumbersListPage : ListPage<SerialNumber, ISerialNumberService>
    {
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, string> _productNames = new();
        private Dictionary<int, string> _locationNames = new();
        private bool _suppressFilterEvents;

        public SerialNumbersListPage(ISerialNumberService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Serial Number Register";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            // Serial register is workflow-driven: hide create/delete.
            _newButton.Visible = false;
            _deleteButton.Visible = false;

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 230,
                "All", "In Stock", "Sold", "In Transit", "Returned",
                "Under Repair", "Reserved", "Damaged", "Expired");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Total Serials", BrandTheme.Primary),
                ("In Stock", BrandTheme.Accent),
                ("Sold", BrandTheme.Warning),
                ("Warranty Expiring", BrandTheme.Danger));

            _searchBox.Properties.NullValuePrompt = "🔍 Serial Number / Product...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try { _statusCombo.SelectedIndex = 0; }
            finally { _suppressFilterEvents = false; }
            base.ClearFilters();
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("SerialNumberValue", "Serial Number", 230),
                CommercialListUi.TextColumn("ProductId", "Product", 240),
                CommercialListUi.TextColumn("LocationId", "Location", 160),
                CommercialListUi.TextColumn("Status", "Status", 150),
                CommercialListUi.TextColumn("ReceivedDate", "Received", 130),
                CommercialListUi.MoneyColumn("Cost", "Cost", 120),
                CommercialListUi.TextColumn("WarrantyExpiryDate", "Warranty Expiry", 170)
            });
        }

        private static string StatusLabel(SerialStatus status) => status switch
        {
            SerialStatus.Available => "In Stock",
            SerialStatus.Sold => "Sold",
            SerialStatus.InTransit => "In Transit",
            SerialStatus.Returned => "Returned",
            SerialStatus.UnderRepair => "Under Repair",
            SerialStatus.Reserved => "Reserved",
            SerialStatus.Damaged => "Damaged",
            SerialStatus.Expired => "Expired",
            _ => status.ToString()
        };

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not SerialNumber serial) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "SerialNumberValue":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    break;
                case "ProductId":
                    e.Value = _productNames.TryGetValue(serial.ProductId, out var product)
                        ? product
                        : $"#{serial.ProductId}";
                    e.FormattingApplied = true;
                    break;
                case "LocationId":
                    e.Value = _locationNames.TryGetValue(serial.LocationId, out var location)
                        ? location
                        : $"#{serial.LocationId}";
                    e.FormattingApplied = true;
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(StatusLabel(serial.Status));
                    e.FormattingApplied = true;
                    switch (serial.Status)
                    {
                        case SerialStatus.Available:
                        case SerialStatus.Returned:
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                            break;
                        case SerialStatus.Sold:
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Accent, BrandTheme.PrimaryText);
                            break;
                        case SerialStatus.Damaged:
                        case SerialStatus.Expired:
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                            break;
                        default:
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                            break;
                    }
                    break;
                case "ReceivedDate":
                    e.Value = serial.ReceivedDate.ToLocalTime().ToString("yyyy-MM-dd");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "WarrantyExpiryDate":
                    if (serial.WarrantyExpiryDate is DateTime warranty)
                    {
                        var days = (warranty.Date - DateTime.Today).Days;
                        e.Value = warranty.ToString("yyyy-MM-dd")
                            + (days < 0 ? " ⚠" : days <= 30 ? $" ({days}d) ⚠" : string.Empty);
                        if (days <= 30 && e.CellStyle != null)
                        {
                            e.CellStyle.ForeColor = BrandTheme.DangerText;
                            e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                        }
                    }
                    else
                    {
                        e.Value = "—";
                    }
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
            }
        }

        protected override async Task<IEnumerable<SerialNumber>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetAllSerialsAsync(null, cancellationToken))
                .Where(s => s.IsActive).ToList();
            await LoadLookupsAsync(cancellationToken);

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(
                    all.Count(s => s.Status == SerialStatus.Available));
                _kpiValues[2].Text = CommercialListUi.Count(
                    all.Count(s => s.Status == SerialStatus.Sold));
                _kpiValues[3].Text = CommercialListUi.Count(all.Count(s =>
                    s.WarrantyExpiryDate is DateTime w
                    && (w.Date - DateTime.Today).Days is >= 0 and <= 30));
            }

            IEnumerable<SerialNumber> filtered = all;
            if (_statusCombo.Text != "All")
                filtered = filtered.Where(s => StatusLabel(s.Status) == _statusCombo.Text);
            return filtered.OrderByDescending(s => s.ReceivedDate).ToList();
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
                // Names are display-only; never block the register.
            }
        }

        protected override IQueryable<SerialNumber> ApplySearchFilter(
            IQueryable<SerialNumber> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var kw = searchText.ToLowerInvariant();
            return query.Where(s =>
                (s.SerialNumberValue ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                ProductNameContains(s.ProductId, kw));
        }

        private bool ProductNameContains(int productId, string keyword) =>
            _productNames.TryGetValue(productId, out var name)
            && name.ToLowerInvariant().Contains(keyword);

        protected override Task OnNewAsync()
        {
            ShowInfo("Serials are generated by stock receipts and stock movements.");
            return Task.CompletedTask;
        }

        protected override Task OnEditAsync(SerialNumber entity)
        {
            ShowInfo("Serial status changes go through stock movement, transfer and warranty workflows.");
            return Task.CompletedTask;
        }

        protected override Task OnDeleteAsync()
        {
            // Retiring a serial is a workflow action (damaged / expired), never a delete.
            ShowInfo("Serials are retired through stock movements, never deleted.");
            return Task.CompletedTask;
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            // Unreachable: OnDeleteAsync is overridden above and never calls this.
            await Task.CompletedTask;
        }
    }
}
