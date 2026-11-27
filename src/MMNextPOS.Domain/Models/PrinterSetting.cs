namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// Printer configuration for receipts, vouchers and label printing.
    /// </summary>
    public class PrinterSetting : EntityBase
    {
        /// <summary>
        /// Short configuration code (e.g. "MAIN-RECEIPT", "KITCHEN-80MM").
        /// </summary>
        public string Code { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        /// <summary>
        /// Installed Windows printer name the document is sent to.
        /// </summary>
        public string PrinterName { get; set; } = string.Empty;

        /// <summary>
        /// Document kind this configuration applies to: Receipt, Invoice, Voucher, Label, Report.
        /// </summary>
        public string DocumentType { get; set; } = "Receipt";

        /// <summary>
        /// Paper size label (e.g. "80mm", "58mm", "A4", "A5").
        /// </summary>
        public string PaperSize { get; set; } = "80mm";

        /// <summary>
        /// Printable paper width in millimetres, used to compute character columns.
        /// </summary>
        public int PaperWidthMm { get; set; } = 80;

        /// <summary>
        /// Copies printed per document.
        /// </summary>
        public int Copies { get; set; } = 1;

        /// <summary>
        /// Number of characters that fit on one line at the configured font size.
        /// </summary>
        public int CharactersPerLine { get; set; } = 42;

        /// <summary>
        /// Whether a drawer kick-out command is sent with the document.
        /// </summary>
        public bool OpenCashDrawer { get; set; } = true;

        /// <summary>
        /// Whether the document is cut automatically after printing.
        /// </summary>
        public bool AutoCut { get; set; } = true;

        /// <summary>
        /// Whether this configuration is the fallback for its document type.
        /// </summary>
        public bool IsDefault { get; set; } = false;

        public bool IsActive { get; set; } = true;
    }
}
