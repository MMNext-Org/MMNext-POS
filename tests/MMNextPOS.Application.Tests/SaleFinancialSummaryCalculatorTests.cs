using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Tests;

public sealed class SaleFinancialSummaryCalculatorTests
{
    [Fact]
    public void Calculate_PartialArReturn_UsesInvoiceDueWithoutSubtractingReturnTwice()
    {
        const int saleId = 101;
        var summary = SaleFinancialSummaryCalculator.Calculate(
            new Sale { Id = saleId, TotalAmount = 100m, Status = "PartiallyReturned" },
            new[] { new Invoice { SaleId = saleId, AmountDue = 40m, Status = "Active" } },
            new[] { new SalesReturn { SaleId = saleId, TotalAmount = 20m, Status = "Completed" } },
            new[] { new Payment { SaleId = saleId, Amount = 40m, Status = "Cleared" } });

        Assert.Equal(100m, summary.GrossSale);
        Assert.Equal(20m, summary.ReturnedAmount);
        Assert.Equal(80m, summary.NetSale);
        Assert.Equal(40m, summary.AmountReceived);
        Assert.Equal(0m, summary.AmountReversed);
        Assert.Equal(40m, summary.NetPaid);
        Assert.Equal(40m, summary.BalanceDue);
        Assert.Equal(40m, summary.InvoiceAmountDue);
        Assert.Equal(0m, summary.InvoiceBalanceVariance);
        Assert.Equal("PartiallyReturned", summary.SaleStatus);
    }

    [Fact]
    public void Calculate_FullyPaidPartialRefund_SubtractsLedgerReversalFromNetPaid()
    {
        const int saleId = 102;
        var summary = SaleFinancialSummaryCalculator.Calculate(
            new Sale { Id = saleId, TotalAmount = 100m, Status = "PartiallyReturned" },
            new[] { new Invoice { SaleId = saleId, AmountDue = 0m, Status = "Paid" } },
            new[] { new SalesReturn { SaleId = saleId, TotalAmount = 20m, Status = "Completed" } },
            new[]
            {
                new Payment { SaleId = saleId, Amount = 100m, Status = "Cleared" },
                new Payment { SaleId = saleId, Amount = -20m, Status = "Reversed" }
            });

        Assert.Equal(100m, summary.GrossSale);
        Assert.Equal(20m, summary.ReturnedAmount);
        Assert.Equal(80m, summary.NetSale);
        Assert.Equal(100m, summary.AmountReceived);
        Assert.Equal(20m, summary.AmountReversed);
        Assert.Equal(80m, summary.NetPaid);
        Assert.Equal(0m, summary.BalanceDue);
        Assert.Equal(0m, summary.InvoiceAmountDue);
    }

    [Fact]
    public void Calculate_FullReturn_ShowsReturnedStatusAndZeroNetSalePaidAndDue()
    {
        const int saleId = 103;
        var summary = SaleFinancialSummaryCalculator.Calculate(
            new Sale { Id = saleId, TotalAmount = 100m, Status = "Returned" },
            new[] { new Invoice { SaleId = saleId, AmountDue = 0m, Status = "Returned" } },
            new[] { new SalesReturn { SaleId = saleId, TotalAmount = 100m, Status = "Completed" } },
            new[]
            {
                new Payment { SaleId = saleId, Amount = 100m, Status = "Cleared" },
                new Payment { SaleId = saleId, Amount = -100m, Status = "Reversed" }
            });

        Assert.Equal(100m, summary.GrossSale);
        Assert.Equal(100m, summary.ReturnedAmount);
        Assert.Equal(0m, summary.NetSale);
        Assert.Equal(100m, summary.AmountReceived);
        Assert.Equal(100m, summary.AmountReversed);
        Assert.Equal(0m, summary.NetPaid);
        Assert.Equal(0m, summary.BalanceDue);
        Assert.Equal("Returned", summary.SaleStatus);
    }

    [Fact]
    public void Calculate_LaterInstallment_ReconcilesCurrentDueWhenStoredInvoiceBalanceIsStale()
    {
        const int saleId = 104;
        var summary = SaleFinancialSummaryCalculator.Calculate(
            new Sale { Id = saleId, TotalAmount = 100m, Status = "Completed" },
            new[] { new Invoice { SaleId = saleId, AmountDue = 60m, Status = "Active" } },
            Array.Empty<SalesReturn>(),
            new[]
            {
                new Payment { SaleId = saleId, Amount = 40m, Status = "Cleared" },
                new Payment { SaleId = saleId, Amount = 20m, Status = "Completed" }
            });

        Assert.Equal(100m, summary.GrossSale);
        Assert.Equal(100m, summary.NetSale);
        Assert.Equal(60m, summary.AmountReceived);
        Assert.Equal(60m, summary.NetPaid);
        Assert.Equal(40m, summary.BalanceDue);
        Assert.Equal(60m, summary.InvoiceAmountDue);
        Assert.Equal(-20m, summary.InvoiceBalanceVariance);
    }
}
