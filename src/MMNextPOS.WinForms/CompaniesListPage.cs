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
    /// Commercial POS companies page: KPI header (companies, active,
    /// inactive, cities served), status filter and active/inactive badge.
    /// </summary>
    public partial class CompaniesListPage : ListPage<Company, ICompanyService>
    {
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private bool _suppressFilterEvents;

        public CompaniesListPage(ICompanyService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Companies";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Active", "Inactive");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Companies", BrandTheme.Primary),
                ("Active Companies", BrandTheme.Accent),
                ("Inactive Companies", BrandTheme.Danger),
                ("Cities", BrandTheme.Warning));
            _searchBox.Properties.NullValuePrompt = "🔍 Code / Company Name...";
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
                CommercialListUi.TextColumn("Code", "Code", 110),
                CommercialListUi.TextColumn("Name", "Company Name", 230),
                CommercialListUi.TextColumn("RegistrationNumber", "Reg. Number", 150),
                CommercialListUi.TextColumn("TaxId", "Tax ID", 130),
                CommercialListUi.TextColumn("City", "City", 130),
                CommercialListUi.TextColumn("Phone", "Phone", 140),
                CommercialListUi.TextColumn("Email", "Email", 200),
                CommercialListUi.TextColumn("IsActive", "Status", 120)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Company company) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "Code":
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "Name":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(company.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, company.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        protected override async Task<IEnumerable<Company>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetAllAsync(cancellationToken)).ToList();

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(all.Count(c => c.IsActive));
                _kpiValues[2].Text = CommercialListUi.Count(all.Count(c => !c.IsActive));
                _kpiValues[3].Text = CommercialListUi.Count(all
                    .Select(c => c.City?.Trim())
                    .Where(city => !string.IsNullOrEmpty(city))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count());
            }

            IEnumerable<Company> filtered = all;
            if (_statusCombo.Text == "Active") filtered = filtered.Where(c => c.IsActive);
            else if (_statusCombo.Text == "Inactive") filtered = filtered.Where(c => !c.IsActive);
            return filtered.ToList();
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<CompanyEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Company();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Company entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<CompanyEditForm>();
            dialog.LoadEntityData(entity);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                dialog.SaveEntityData(entity);
                await _service.UpdateAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteAsync(id, cancellationToken);
        }
    }
}
