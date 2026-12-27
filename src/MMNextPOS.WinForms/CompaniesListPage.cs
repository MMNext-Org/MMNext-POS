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
        private bool _busy;
        private Font? _boldCellFont;
        private string? _boldCellFontFamily;

        // CellFormatting fires per cell per paint: allocating a Font
        // there leaks GDI handles. Cache one, keyed by family so a
        // language/font switch still picks the new family up.
        private Font BoldCellFont
        {
            get
            {
                if (_boldCellFont == null || _boldCellFontFamily != BrandTheme.FontFamily)
                {
                    _boldCellFont?.Dispose();
                    _boldCellFontFamily = BrandTheme.FontFamily;
                    _boldCellFont = new Font(_boldCellFontFamily, BrandTheme.BodySize, FontStyle.Bold);
                }
                return _boldCellFont;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _boldCellFont?.Dispose();
            base.Dispose(disposing);
        }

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
            if (e.RowIndex < 0 || e.RowIndex >= _grid.Rows.Count ||
                e.ColumnIndex < 0 || e.ColumnIndex >= _grid.Columns.Count ||
                _grid.Rows[e.RowIndex].DataBoundItem is not Company company) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "Code":
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        e.CellStyle.Font = BoldCellFont;
                    }
                    break;
                case "Name":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = BoldCellFont;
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
            var all = ((await _service.GetAllAsync(cancellationToken))
                ?? Enumerable.Empty<Company>()).ToList();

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

            // SelectedIndex, not Text: filter logic must not depend on
            // the (localized) display text of the combo.
            IEnumerable<Company> filtered = all;
            if (_statusCombo.SelectedIndex == 1) filtered = filtered.Where(c => c.IsActive);
            else if (_statusCombo.SelectedIndex == 2) filtered = filtered.Where(c => !c.IsActive);
            return filtered.ToList();
        }

        protected override async Task OnNewAsync()
        {
            // The toolbar stays enabled while the save is in flight;
            // without this a second click opens a second dialog and
            // can insert a duplicate company.
            if (_busy) return;
            _busy = true;
            try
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
            finally { _busy = false; }
        }

        protected override async Task OnEditAsync(Company entity)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                using var dialog = _serviceProvider.GetRequiredService<CompanyEditForm>();
                dialog.LoadEntityData(entity);
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    dialog.SaveEntityData(entity);
                    if (!entity.IsActive && IsOwnCompany(entity.Id))
                        throw new InvalidOperationException(
                            "You cannot deactivate the company you are signed in to.");
                    await _service.UpdateAsync(entity, CancellationToken);
                    await LoadAsync();
                }
            }
            finally { _busy = false; }
        }

        private bool IsOwnCompany(int companyId)
        {
            var session = _serviceProvider.GetService<IUserSession>();
            return session?.CurrentUser?.CompanyId == companyId;
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            if (IsOwnCompany(id))
                throw new InvalidOperationException(
                    "You cannot delete the company you are signed in to.");
            await _service.DeleteAsync(id, cancellationToken);
        }
    }
}
