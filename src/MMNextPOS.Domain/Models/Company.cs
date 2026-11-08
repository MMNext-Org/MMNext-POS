namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// Company / business entity for multi-company support.
    /// </summary>
    public class Company : EntityBase
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? RegistrationNumber { get; set; }
        public string? TaxId { get; set; }
        public string? Address { get; set; }
        public string? City { get; set; }
        public string? Country { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? Website { get; set; }
        public string? LogoPath { get; set; }
        public bool IsActive { get; set; } = true;

        /// <summary>
        /// Product search matching behavior for sales forms.
        /// "Contains" = keyword matches anywhere in Sku/Name/Barcode (default).
        /// "StartsWith" = keyword must match the beginning of Sku/Name/Barcode.
        /// </summary>
        public string SearchMethod { get; set; } = "Contains";
    }
}
