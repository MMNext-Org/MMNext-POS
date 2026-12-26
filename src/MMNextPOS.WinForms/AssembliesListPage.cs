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
    /// Commercial POS assemblies (BOM) page: KPI header (assemblies,
    /// active, total build cost, average cost), status filter, output
    /// product name (not raw ID), component count, build cost and unit
    /// cost, location name, status badge, a component-list dialog and a
    /// Build action that runs the existing
    /// <see cref="IAssemblyService.BuildAssemblyAsync"/> stock logic.
    /// </summary>
    public partial class AssembliesListPage : ListPage<Assembly, IInventoryService>
    {
        private NativeButton _componentsButton = null!;
        private NativeButton _buildButton = null!;
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, string> _productNames = new();
        private Dictionary<int, string> _locationNames = new();
        private Dictionary<int, int> _componentCounts = new();
        private bool _suppressFilterEvents;

        public AssembliesListPage(IInventoryService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Assemblies (BOM)";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            _componentsButton = AppendToolbarButton("🧩 Components", async (s, e) => await OnComponentsAsync(), 190);
            _componentsButton.Enabled = false;
            _buildButton = AppendToolbarButton("🔨 Build", async (s, e) => await OnBuildAsync(), 150);
            _buildButton.ToolTip = "Build this assembly: consume components, add output stock";
            _buildButton.Enabled = false;

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 210,
                "All", "Active", "Inactive", "Completed", "Cancelled");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Assemblies", BrandTheme.Primary),
                ("Active Assemblies", BrandTheme.Accent),
                ("Total Build Cost", BrandTheme.Warning),
                ("Average Cost", BrandTheme.Danger));

            _searchBox.Properties.NullValuePrompt = "🔍 Assembly # / Output Product...";
            _grid.SelectionChanged += (s, e) =>
            {
                _componentsButton.Enabled = SelectedEntity != null;
                _buildButton.Enabled = SelectedEntity != null;
            };
            _grid.CellDoubleClick += async (s, e) =>
            {
                if (e.RowIndex >= 0) await OnComponentsAsync();
            };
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
                CommercialListUi.TextColumn("AssemblyNo", "Assembly #", 150),
                CommercialListUi.TextColumn("OutputProductId", "Output Product", 240),
                CommercialListUi.TextColumn("OutputQuantity", "Output Qty", 110),
                CommercialListUi.TextColumn("ComponentCount", "Components", 120),
                CommercialListUi.MoneyColumn("TotalCost", "Build Cost", 140),
                CommercialListUi.MoneyColumn("UnitCost", "Unit Cost", 130),
                CommercialListUi.TextColumn("LocationId", "Location", 160),
                CommercialListUi.TextColumn("AssemblyDate", "Date", 140),
                CommercialListUi.TextColumn("Status", "Status", 130)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Assembly assembly) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "OutputProductId":
                    e.Value = _productNames.TryGetValue(assembly.OutputProductId, out var product)
                        ? product
                        : $"#{assembly.OutputProductId}";
                    e.FormattingApplied = true;
                    break;
                case "OutputQuantity":
                    e.Value = assembly.OutputQuantity.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "ComponentCount":
                    e.Value = _componentCounts.TryGetValue(assembly.Id, out var count)
                        ? count.ToString("#,##0")
                        : "—";
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "UnitCost":
                    e.Value = assembly.OutputQuantity > 0
                        ? (assembly.TotalCost / assembly.OutputQuantity).ToString("#,##0")
                        : "—";
                    e.FormattingApplied = true;
                    break;
                case "LocationId":
                    e.Value = assembly.LocationId is int lid
                        && _locationNames.TryGetValue(lid, out var location)
                        ? location
                        : "—";
                    e.FormattingApplied = true;
                    break;
                case "AssemblyDate":
                    e.Value = assembly.AssemblyDate.ToLocalTime().ToString("yyyy-MM-dd");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(assembly.Status ?? string.Empty);
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, assembly.Status);
                    break;
            }
        }

        protected override async Task<IEnumerable<Assembly>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetAssembliesAsync(cancellationToken)).ToList();
            await LoadLookupsAsync(all, cancellationToken);

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(
                    all.Count(a => string.Equals(a.Status, "Active", StringComparison.OrdinalIgnoreCase)));
                _kpiValues[2].Text = CommercialListUi.Money(all.Sum(a => a.TotalCost));
                _kpiValues[3].Text = CommercialListUi.Money(
                    all.Count == 0 ? 0m : all.Average(a => a.TotalCost));
            }

            IEnumerable<Assembly> filtered = all;
            if (_statusCombo.Text != "All")
                filtered = filtered.Where(a =>
                    string.Equals(a.Status, _statusCombo.Text, StringComparison.OrdinalIgnoreCase));
            return filtered.OrderByDescending(a => a.AssemblyDate).ToList();
        }

        private async Task LoadLookupsAsync(List<Assembly> all, CancellationToken cancellationToken)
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

            _componentCounts = new Dictionary<int, int>();
            foreach (var assembly in all)
            {
                try
                {
                    var details = await _service.GetAssemblyDetailsAsync(assembly.Id, cancellationToken);
                    _componentCounts[assembly.Id] = details.Count;
                }
                catch
                {
                    // Component count is best-effort display data.
                }
            }
        }

        protected override IQueryable<Assembly> ApplySearchFilter(IQueryable<Assembly> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var kw = searchText.ToLowerInvariant();
            return query.Where(a =>
                (a.AssemblyNo ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                ProductNameContains(a.OutputProductId, kw));
        }

        private bool ProductNameContains(int productId, string keyword) =>
            _productNames.TryGetValue(productId, out var name)
            && name.ToLowerInvariant().Contains(keyword);

        private async Task OnComponentsAsync()
        {
            var assembly = SelectedEntity;
            if (assembly == null)
            {
                ShowInfo("Select an assembly first.");
                return;
            }
            var details = await _service.GetAssemblyDetailsAsync(assembly.Id, CancellationToken);
            var lines = details.Select(d =>
            {
                var name = _productNames.TryGetValue(d.ComponentProductId, out var n)
                    ? n
                    : $"#{d.ComponentProductId}";
                return $"• {name}  × {d.Quantity:#,##0}  @ {d.UnitCost:#,##0}  =  {d.LineTotal:#,##0} Ks";
            });
            var output = _productNames.TryGetValue(assembly.OutputProductId, out var outputName)
                ? outputName
                : $"#{assembly.OutputProductId}";
            ShowInfo(
                $"{assembly.AssemblyNo} → {output} × {assembly.OutputQuantity:#,##0}\n\n"
                + (details.Count == 0
                    ? FormLocalizer.Translate("No components recorded.")
                    : string.Join("\n", lines))
                + $"\n\n{FormLocalizer.Translate("Build Cost")}: {assembly.TotalCost:#,##0} Ks");
        }

        private async Task OnBuildAsync()
        {
            var assembly = SelectedEntity;
            if (assembly == null)
            {
                ShowInfo("Select an assembly first.");
                return;
            }
            var input = ShowInputBox(
                FormLocalizer.Translate("Build quantity (output units):"),
                FormLocalizer.Translate("Build Assembly"),
                Math.Max(assembly.OutputQuantity, 1).ToString());
            if (input == null) return;
            if (!int.TryParse(input.Trim(), out var quantity) || quantity <= 0)
            {
                ShowError("Enter a valid quantity greater than zero.");
                return;
            }
            if (!ShowConfirm($"Build {quantity:#,##0} unit(s) of {assembly.AssemblyNo}? Component stock will be consumed."))
                return;

            var assemblyService = _serviceProvider.GetService<IAssemblyService>();
            if (assemblyService == null)
            {
                ShowError("Assembly service not available.");
                return;
            }
            var userId = _serviceProvider.GetService<IUserSession>()?.CurrentUser?.Id ?? 1;
            await assemblyService.BuildAssemblyAsync(assembly.Id, quantity, userId, CancellationToken);
            await LoadAsync();
            ShowInfo($"Assembly {assembly.AssemblyNo} built: {quantity:#,##0} unit(s).");
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = new AssemblyEditForm(new Assembly());
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Assembly();
                dialog.SaveEntityData(entity);
                await _service.AddAssemblyAsync(entity, dialog.GetDetails(), CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Assembly entity)
        {
            var details = await _service.GetAssemblyDetailsAsync(entity.Id, CancellationToken);
            using var dialog = new AssemblyEditForm(entity, details);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                dialog.SaveEntityData(entity);
                await _service.UpdateAssemblyAsync(entity, dialog.GetDetails(), CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteAssemblyAsync(id, cancellationToken);
        }
    }
}
