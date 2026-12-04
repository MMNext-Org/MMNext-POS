namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// Net units sold for a product, after completed returns linked to the original sale lines.
    /// </summary>
    public sealed class TopProductSummary
    {
        public int ProductId { get; set; }
        public string ProductName { get; set; } = string.Empty;
        public long QuantitySold { get; set; }
    }
}
