using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// Base class for voucher/slip/invoice/receipt reports on the template
    /// engine (see REPORTS-MIGRATION.md). Replaces the XtraReport
    /// the former XtraReport BaseReport versions: the concrete report keeps its
    /// constructor and PopulateAsync query logic, but instead of building
    /// XRTable rows and setting XRLabel text it calls
    /// <see cref="AddMetaLine"/>, <see cref="AddRow(string[])"/> and
    /// <see cref="AddTotalsLine"/>; layout is the
    /// <see cref="VoucherTemplate"/> value it supplies (A4/A5/thermal).
    /// Printing/preview goes through <see cref="ReportPrintHost"/> and
    /// <see cref="ExportToPdf(Stream)"/> keeps the old byte contract for
    /// callers that save a .pdf (NewSale/LiveSale receipt printing).
    /// </summary>
    public abstract class VoucherReportBase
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
        protected IStockTransferService? _transferService;
        protected IAssemblyService? _assemblyService;
        protected IPurchaseReturnService? _purchaseReturnService;
        protected ISaleTempService? _saleTempService;
        protected IStarReorderReportRepository? _reorderRepo;

        private readonly List<string> _metaLines = new();
        private readonly List<TableRow> _rows = new();
        private readonly List<string> _totalsLines = new();

        protected VoucherReportBase(VoucherTemplate template)
        {
            Template = template ?? throw new ArgumentNullException(nameof(template));
        }

        public VoucherTemplate Template { get; }

        public string DisplayName => Template.Title;

        /// <summary>Meta lines added by the last PopulateAsync call.</summary>
        public IReadOnlyList<string> MetaLines => _metaLines;

        /// <summary>Line rows added by the last PopulateAsync call.</summary>
        public IReadOnlyList<TableRow> Rows => _rows;

        /// <summary>Totals lines added by the last PopulateAsync call.</summary>
        public IReadOnlyList<string> TotalsLines => _totalsLines;

        /// <summary>
        /// Clears previously populated data. PopulateAsync implementations
        /// call this first so re-populating a report does not duplicate
        /// rows (the XtraReport versions cleared their detail table).
        /// </summary>
        protected void BeginPopulate()
        {
            _metaLines.Clear();
            _rows.Clear();
            _totalsLines.Clear();
        }

        protected void AddMetaLine(string line)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                _metaLines.Add(line);
            }
        }

        protected void AddRow(params string?[] cells) => _rows.Add(new TableRow(cells));

        protected void AddTotalsLine(string line)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                _totalsLines.Add(line);
            }
        }

        /// <summary>Builds the printable document from populated data.</summary>
        public VoucherReportDocument CreateDocument() =>
            new(Template, _metaLines, _rows, _totalsLines);

        /// <summary>Shows preview for already-populated data.</summary>
        public void ShowPreview(IWin32Window? owner) =>
            ReportPrintHost.ShowPreview(owner, CreateDocument());

        /// <summary>Shows the printer-picker dialog for populated data.</summary>
        public void Print(IWin32Window? owner) =>
            ReportPrintHost.Print(owner, CreateDocument());

        /// <summary>
        /// Writes the populated document as PDF bytes. Signature matches
        /// the XtraReport method existing callers use.
        /// </summary>
        public void ExportToPdf(Stream stream)
        {
            ArgumentNullException.ThrowIfNull(stream);
            byte[] bytes = CreateDocument().ToPdfBytes();
            stream.Write(bytes, 0, bytes.Length);
        }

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
