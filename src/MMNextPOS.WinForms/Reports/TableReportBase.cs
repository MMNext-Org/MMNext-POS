using System;
using System.Collections.Generic;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// Base class for summary-table reports on the template engine
    /// (see REPORTS-MIGRATION.md). Replaces the XtraReport
    /// the former XtraReport BaseReport versions: the concrete report keeps its
    /// constructor and PopulateAsync query/aggregation logic, but instead
    /// of building XRTable rows and setting XRLabel text it calls
    /// <see cref="AddRow(string[])"/>, <see cref="AddParameterLine"/> and
    /// <see cref="AddSummaryLine"/>; layout is the
    /// <see cref="TableTemplate"/> value it supplies. Printing/preview goes
    /// through <see cref="ReportPrintHost"/> and the old PDF-byte contract
    /// is served by CSV export (<see cref="TableReportDocument.ToCsvBytes"/>).
    /// </summary>
    public abstract class TableReportBase
    {
        // Service fields keep the BaseReport names so migrated PopulateAsync
        // bodies compile unchanged.
        protected ISalesService? _salesService;
        protected IProductService? _productService;
        protected ICustomerService? _customerService;
        protected ISupplierService? _supplierService;
        protected IInventoryService? _inventoryService;
        protected IOutstandingService? _outstandingService;
        protected IPurchaseService? _purchaseService;
        protected ISettingService? _settingService;
        protected ILocationService? _locationService;
        protected IReportService? _reportService;

        private readonly List<string> _parameterLines = new();
        private readonly List<TableRow> _rows = new();
        private readonly List<string> _summaryLines = new();
        private string?[]? _totalsRow;

        protected TableReportBase(TableTemplate template)
        {
            Template = template ?? throw new ArgumentNullException(nameof(template));
        }

        public TableTemplate Template { get; }

        public string DisplayName => Template.Title;

        /// <summary>Rows added by the last PopulateAsync call.</summary>
        public IReadOnlyList<TableRow> Rows => _rows;

        /// <summary>Parameter lines added by the last PopulateAsync call.</summary>
        public IReadOnlyList<string> ParameterLines => _parameterLines;

        /// <summary>Footer summary lines added by the last PopulateAsync call.</summary>
        public IReadOnlyList<string> SummaryLines => _summaryLines;

        /// <summary>
        /// Clears previously populated data. PopulateAsync implementations
        /// call this first so re-populating a report does not duplicate
        /// rows (the XtraReport versions cleared their detail table).
        /// </summary>
        protected void BeginPopulate()
        {
            _parameterLines.Clear();
            _rows.Clear();
            _summaryLines.Clear();
            _totalsRow = null;
        }

        protected void AddParameterLine(string line) => _parameterLines.Add(line);

        protected void AddRow(params string?[] cells) => _rows.Add(new TableRow(cells));

        protected void AddRow(TableRowStyle style, params string?[] cells) =>
            _rows.Add(new TableRow(cells, style));

        protected void SetTotalsRow(params string?[] cells) => _totalsRow = cells;

        protected void AddSummaryLine(string line) => _summaryLines.Add(line);

        /// <summary>Builds the printable document from populated data.</summary>
        public TableReportDocument CreateDocument() =>
            new(Template, _parameterLines, _rows, _totalsRow, _summaryLines);

        /// <summary>Shows preview for already-populated data.</summary>
        public void ShowPreview(IWin32Window? owner) =>
            ReportPrintHost.ShowPreview(owner, CreateDocument());

        /// <summary>Shows the printer-picker dialog for populated data.</summary>
        public void Print(IWin32Window? owner) =>
            ReportPrintHost.Print(owner, CreateDocument());

        // Formatting helpers keep the BaseReport signatures so migrated
        // PopulateAsync bodies compile unchanged.

        protected string FormatCurrency(decimal value, string currencySymbol = "K") =>
            $"{currencySymbol} {value:N2}";

        protected string FormatDate(DateTime? date, string format = "yyyy-MM-dd") =>
            date?.ToString(format) ?? string.Empty;

        protected string FormatDateTime(DateTime? dateTime, string format = "yyyy-MM-dd HH:mm") =>
            dateTime?.ToString(format) ?? string.Empty;
    }
}
