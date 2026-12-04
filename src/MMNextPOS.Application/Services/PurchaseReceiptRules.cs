namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Shared eligibility and cumulative-quantity rules for receiving purchase orders.
    /// </summary>
    public static class PurchaseReceiptRules
    {
        public static bool IsReceivableStatus(string? status)
        {
            return status is "Active" or "PartiallyReceived";
        }

        public static bool IsValidCumulativeQuantity(
            int requestedQuantity,
            int alreadyReceivedQuantity,
            int orderedQuantity)
        {
            return requestedQuantity >= alreadyReceivedQuantity
                && requestedQuantity <= orderedQuantity;
        }
    }
}
