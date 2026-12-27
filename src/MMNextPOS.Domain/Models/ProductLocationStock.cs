namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// Stock balance of one product at one location (warehouse/branch).
    /// Products.StockQuantity remains the global total; a row here means
    /// the product is location-tracked at that location and outbound
    /// moves from it are enforced against this balance. Rows are
    /// created by inbound moves (purchase/transfer-in/receive) so
    /// existing installs keep working without a data backfill.
    /// </summary>
    public class ProductLocationStock : EntityBase
    {
        public int ProductId { get; set; }
        public int LocationId { get; set; }
        public int Quantity { get; set; }
    }
}
