using System.Globalization;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms;

internal static class PurchaseReturnListFilters
{
    internal static IReadOnlyList<string> StatusOptions { get; } = Array.AsReadOnly(new[]
    {
        "All",
        "Active",
        "PartiallyReceived",
        "Received",
        "Cancelled"
    });

    internal static IQueryable<PurchaseReturn> ApplySearch(IQueryable<PurchaseReturn> query, string searchText)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (string.IsNullOrWhiteSpace(searchText))
        {
            return query;
        }

        var term = searchText.Trim();
        return query.Where(purchaseReturn =>
            Contains(purchaseReturn.Id.ToString(CultureInfo.InvariantCulture), term)
            || Contains(purchaseReturn.ReturnNo, term)
            || Contains(purchaseReturn.PurchaseId.ToString(CultureInfo.InvariantCulture), term)
            || Contains(purchaseReturn.SupplierId.ToString(CultureInfo.InvariantCulture), term)
            || Contains(purchaseReturn.Reason, term)
            || Contains(purchaseReturn.Status, term)
            || Contains(purchaseReturn.Notes, term));
    }

    internal static IQueryable<PurchaseReturn> ApplyDateFrom(IQueryable<PurchaseReturn> query, DateTime dateFrom)
    {
        ArgumentNullException.ThrowIfNull(query);
        var firstDate = dateFrom.Date;
        return query.Where(purchaseReturn => purchaseReturn.ReturnDate.Date >= firstDate);
    }

    internal static IQueryable<PurchaseReturn> ApplyDateTo(IQueryable<PurchaseReturn> query, DateTime dateTo)
    {
        ArgumentNullException.ThrowIfNull(query);
        var lastDate = dateTo.Date;
        return query.Where(purchaseReturn => purchaseReturn.ReturnDate.Date <= lastDate);
    }

    internal static IQueryable<PurchaseReturn> ApplyStatus(IQueryable<PurchaseReturn> query, string status)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        return query.Where(purchaseReturn => string.Equals(
            purchaseReturn.Status,
            status,
            StringComparison.OrdinalIgnoreCase));
    }

    private static bool Contains(string? value, string term)
    {
        return value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
    }
}
