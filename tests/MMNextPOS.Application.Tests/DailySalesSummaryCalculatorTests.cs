using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Tests;

public sealed class DailySalesSummaryCalculatorTests
{
    [Fact]
    public void Calculate_AttributesSalesReceiptsReversalsAndReturnsToTheirOwnDates()
    {
        var reportDate = new DateTime(2026, 11, 27);
        var previousSale = new Sale { Id = 1, SaleDate = reportDate.AddDays(-1), TotalAmount = 50m, Status = "PartiallyReturned" };
        var saleOpenedToday = new Sale { Id = 2, SaleDate = reportDate.AddHours(9), TotalAmount = 100m, Status = "Completed" };
        var voidedSale = new Sale { Id = 3, SaleDate = reportDate.AddHours(10), TotalAmount = 500m, Status = "Voided" };
        var draftSale = new Sale { Id = 4, SaleDate = reportDate.AddHours(10), TotalAmount = 600m, Status = "Draft" };
        var heldSale = new Sale { Id = 5, SaleDate = reportDate.AddHours(10), TotalAmount = 700m, Status = "Hold" };
        var payments = new[]
        {
            new Payment { SaleId = 1, PaymentDate = reportDate.AddHours(8), Amount = 50m, Method = "Card", Status = "Cleared" },
            new Payment { SaleId = 2, PaymentDate = reportDate.AddHours(9), Amount = 40m, Method = "Cash", Status = "Completed" },
            new Payment { SaleId = 1, PaymentDate = reportDate.AddHours(11), Amount = -10m, Method = "Card", Status = "Reversed" },
            new Payment { SaleId = 2, PaymentDate = reportDate.AddDays(1), Amount = 999m, Method = "Cash", Status = "Cleared" }
        };
        var returns = new[]
        {
            new SalesReturn { SaleId = 1, ReturnDate = reportDate.AddHours(12), TotalAmount = 15m, Status = "Completed" },
            new SalesReturn { SaleId = 2, ReturnDate = reportDate.AddHours(13), TotalAmount = 20m, Status = "Completed" },
            new SalesReturn { SaleId = 1, ReturnDate = reportDate.AddDays(1), TotalAmount = 20m, Status = "Completed" }
        };

        var result = DailySalesSummaryCalculator.Calculate(reportDate, new[] { previousSale, saleOpenedToday, voidedSale, draftSale, heldSale }, payments, returns);

        Assert.Equal(1, result.SalesCount);
        Assert.Equal(100m, result.GrossSales);
        Assert.Equal(40m, result.CashReceipts);
        Assert.Equal(50m, result.OtherReceipts);
        Assert.Equal(40m, result.BalanceDueForSalesOpenedToday);
        Assert.Equal(10m, result.LedgerOnlyPaymentReversals);
        Assert.Equal(35m, result.ReturnsProcessed);
    }

    [Fact]
    public void Calculate_ExcludesSupplierDisbursementsAndReversalsFromCustomerReceiptTotals()
    {
        var reportDate = new DateTime(2026, 11, 27);
        var payments = new[]
        {
            new Payment { SaleId = 5, PaymentDate = reportDate.AddHours(9), Amount = 25m, Method = "Cash", Status = "Cleared" },
            new Payment { CustomerId = 17, PaymentDate = reportDate.AddHours(10), Amount = 15m, Method = "Card", Status = "Completed" },
            new Payment { PaymentType = "Supplier", SupplierId = 9, PurchaseId = 22, PaymentDate = reportDate.AddHours(11), Amount = 100m, Method = "Cash", Status = "Completed" },
            new Payment { PaymentType = "Supplier", SupplierId = 9, PurchaseId = 22, PaymentDate = reportDate.AddHours(12), Amount = -10m, Method = "Cash", Status = "Reversed" }
        };

        var result = DailySalesSummaryCalculator.Calculate(
            reportDate,
            Array.Empty<Sale>(),
            payments,
            Array.Empty<SalesReturn>());

        Assert.Equal(25m, result.CashReceipts);
        Assert.Equal(15m, result.OtherReceipts);
        Assert.Equal(0m, result.LedgerOnlyPaymentReversals);
    }

    [Fact]
    public void GetPostedReceiptsForSaleOnDate_DoesNotIncludeLaterReceiptsOrReversals()
    {
        var day = new DateTime(2026, 11, 27);
        var payments = new[]
        {
            new Payment { SaleId = 5, PaymentDate = day, Amount = 25m, Method = "Cash", Status = "Cleared" },
            new Payment { SaleId = 5, PaymentDate = day.AddDays(1), Amount = 75m, Method = "Cash", Status = "Cleared" },
            new Payment { SaleId = 5, PaymentDate = day, Amount = -5m, Method = "Cash", Status = "Reversed" }
        };

        var receipts = DailySalesSummaryCalculator.GetPostedReceiptsForSaleOnDate(5, day, payments);

        var receipt = Assert.Single(receipts);
        Assert.Equal(25m, receipt.Amount);
    }

    [Fact]
    public void GetPostedReturnAmountForSaleOnDate_OnlyCountsPostedReturnsForThatSaleAndDate()
    {
        var day = new DateTime(2026, 11, 27);
        var returns = new[]
        {
            new SalesReturn { SaleId = 5, ReturnDate = day, TotalAmount = 20m, Status = "Completed" },
            new SalesReturn { SaleId = 5, ReturnDate = day.AddHours(2), TotalAmount = -8m, Status = "Completed" },
            new SalesReturn { SaleId = 5, ReturnDate = day.AddHours(1), TotalAmount = 5m, Status = "Cancelled" },
            new SalesReturn { SaleId = 5, ReturnDate = day.AddDays(1), TotalAmount = 40m, Status = "Completed" },
            new SalesReturn { SaleId = 6, ReturnDate = day, TotalAmount = 60m, Status = "Completed" }
        };

        var amount = DailySalesSummaryCalculator.GetPostedReturnAmountForSaleOnDate(5, day, returns);

        Assert.Equal(20m, amount);
    }
}
