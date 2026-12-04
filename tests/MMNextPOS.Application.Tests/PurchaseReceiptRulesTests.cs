using MMNextPOS.Application.Services;

namespace MMNextPOS.Application.Tests
{
    public class PurchaseReceiptRulesTests
    {
        [Theory]
        [InlineData("Active", true)]
        [InlineData("PartiallyReceived", true)]
        [InlineData("Hold", false)]
        [InlineData("Returned", false)]
        [InlineData("Cancelled", false)]
        [InlineData("Received", false)]
        [InlineData(null, false)]
        public void IsReceivableStatus_MatchesSupportedStatuses(string? status, bool expected)
        {
            Assert.Equal(expected, PurchaseReceiptRules.IsReceivableStatus(status));
        }

        [Theory]
        [InlineData(0, 0, 5, true)]
        [InlineData(3, 3, 5, true)]
        [InlineData(5, 3, 5, true)]
        [InlineData(2, 3, 5, false)]
        [InlineData(6, 3, 5, false)]
        public void IsValidCumulativeQuantity_EnforcesReceivedToOrderedBounds(
            int requestedQuantity,
            int alreadyReceivedQuantity,
            int orderedQuantity,
            bool expected)
        {
            Assert.Equal(expected, PurchaseReceiptRules.IsValidCumulativeQuantity(
                requestedQuantity, alreadyReceivedQuantity, orderedQuantity));
        }
    }
}
