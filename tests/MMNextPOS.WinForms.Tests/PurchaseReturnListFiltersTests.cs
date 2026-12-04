using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms;

namespace MMNextPOS.WinForms.Tests;

public sealed class PurchaseReturnListFiltersTests
{
    [Theory]
    [InlineData("pr-my-042")]
    [InlineData("42007")]
    [InlineData("73")]
    [InlineData("damaged outer")]
    [InlineData("partiallyreceived")]
    [InlineData("inspection pending")]
    [InlineData("19")]
    public void ApplySearch_MatchesReturnIdentifiersAndTextCaseInsensitively(string searchText)
    {
        var returns = new[]
        {
            new PurchaseReturn
            {
                Id = 19,
                ReturnNo = "PR-MY-042",
                PurchaseId = 42007,
                SupplierId = 73,
                Reason = "Damaged outer box",
                Status = "PartiallyReceived",
                Notes = "Inspection pending"
            },
            new PurchaseReturn
            {
                Id = 20,
                ReturnNo = "PR-MY-043",
                PurchaseId = 800,
                SupplierId = 8,
                Reason = null,
                Status = "Active",
                Notes = null
            }
        };

        var result = PurchaseReturnListFilters.ApplySearch(returns.AsQueryable(), searchText).ToList();

        var match = Assert.Single(result);
        Assert.Equal(19, match.Id);
    }

    [Fact]
    public void ApplyDateFrom_IncludesTheWholeStartingCalendarDay()
    {
        var startDate = new DateTime(2026, 12, 1);
        var returns = CreateDateRangeReturns(startDate);

        var result = PurchaseReturnListFilters.ApplyDateFrom(returns.AsQueryable(), startDate.AddHours(15)).ToList();

        Assert.Equal(new[] { 2, 3, 4 }, result.Select(purchaseReturn => purchaseReturn.Id));
    }

    [Fact]
    public void ApplyDateTo_IncludesTheWholeEndingCalendarDay()
    {
        var endDate = new DateTime(2026, 12, 2);
        var returns = CreateDateRangeReturns(new DateTime(2026, 12, 1));

        var result = PurchaseReturnListFilters.ApplyDateTo(returns.AsQueryable(), endDate.AddHours(8)).ToList();

        Assert.Equal(new[] { 1, 2, 3 }, result.Select(purchaseReturn => purchaseReturn.Id));
    }

    [Fact]
    public void ApplyStatus_MatchesPartiallyReceivedWithoutMatchingReceived()
    {
        var returns = new[]
        {
            new PurchaseReturn { Id = 1, Status = "PartiallyReceived" },
            new PurchaseReturn { Id = 2, Status = "partiallyreceived" },
            new PurchaseReturn { Id = 3, Status = "Received" },
            new PurchaseReturn { Id = 4, Status = "Active" }
        };

        var result = PurchaseReturnListFilters.ApplyStatus(returns.AsQueryable(), "PARTIALLYRECEIVED").ToList();

        Assert.Equal(new[] { 1, 2 }, result.Select(purchaseReturn => purchaseReturn.Id));
    }

    [Fact]
    public void StatusOptions_IncludePartiallyReceived()
    {
        Assert.Equal(
            new[] { "All", "Active", "PartiallyReceived", "Received", "Cancelled" },
            PurchaseReturnListFilters.StatusOptions);
    }

    private static PurchaseReturn[] CreateDateRangeReturns(DateTime startDate)
    {
        var endDate = startDate.AddDays(1);
        return new[]
        {
            new PurchaseReturn { Id = 1, ReturnDate = startDate.AddTicks(-1) },
            new PurchaseReturn { Id = 2, ReturnDate = startDate },
            new PurchaseReturn { Id = 3, ReturnDate = endDate.AddHours(23).AddMinutes(59) },
            new PurchaseReturn { Id = 4, ReturnDate = endDate.AddDays(1) }
        };
    }
}
