using System;
using System.Globalization;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class SalePrintServiceTests
    {
        private readonly SalePrintService _service = new();

        [Fact]
        public async Task GenerateSalePrintAsync_IncludesItemsAdjustmentsAndPersistedTotals()
        {
            var sale = new Sale
            {
                Id = 42,
                InvoiceNo = "INV-2026-000042",
                SaleDate = new DateTime(2026, 11, 27, 14, 5, 0),
                CustomerName = "Mya Thandar",
                Status = "Completed",
                TotalAmount = 117m,
                SaleDetails = new List<SaleDetail>
                {
                    new()
                    {
                        ProductId = 1,
                        Quantity = 2,
                        UnitPrice = 50m,
                        DiscountAmount = 10m,
                        TaxAmount = 5m,
                        LineTotal = 95m,
                        Product = new Product { Id = 1, Name = "Learning Workbook" }
                    },
                    new()
                    {
                        ProductId = 2,
                        Quantity = 1,
                        UnitPrice = 20m,
                        TaxAmount = 2m,
                        LineTotal = 22m,
                        Product = new Product { Id = 2, Name = "Number Cards" }
                    }
                }
            };

            var receipt = await _service.GenerateSalePrintAsync(sale);

            Assert.Contains("SALE RECEIPT", receipt);
            Assert.Contains("Invoice: INV-2026-000042", receipt);
            Assert.Contains("Date: 2026-11-27 14:05", receipt);
            Assert.Contains("Customer: Mya Thandar", receipt);
            Assert.Contains("Status: Completed", receipt);
            Assert.Contains("Learning Workbook", receipt);
            Assert.Contains("Quantity: 2 × 50.00", receipt);
            Assert.Contains("Discount: 10.00", receipt);
            Assert.Contains("Tax: 5.00", receipt);
            Assert.Contains("Line total: 95.00", receipt);
            Assert.Contains("Number Cards", receipt);
            Assert.Contains($"Subtotal: {Format(120m)}", receipt);
            Assert.Contains($"Discount: -{Format(10m)}", receipt);
            Assert.Contains($"Tax: {Format(7m)}", receipt);
            Assert.Contains($"Total: {Format(117m)}", receipt);
        }

        [Fact]
        public async Task GenerateSalePrintAsync_CashOverpayment_ShowsAppliedPaymentTenderAndChange()
        {
            var sale = new Sale { TotalAmount = 10m };
            var settlement = new SaleReceiptSettlement(15m, 10m, 0m, 5m, "Cash");

            var receipt = await _service.GenerateSalePrintAsync(sale, settlement);

            Assert.Contains($"Paid: {Format(10m)}", receipt);
            Assert.Contains("Payment method: Cash", receipt);
            Assert.Contains($"Cash received: {Format(15m)}", receipt);
            Assert.Contains($"Change due: {Format(5m)}", receipt);
            Assert.Contains($"Balance due: {Format(0m)}", receipt);
        }

        [Fact]
        public async Task GenerateSalePrintAsync_PartialPayment_ShowsPaidAmountAndRemainingBalance()
        {
            var sale = new Sale { TotalAmount = 30m };
            var settlement = new SaleReceiptSettlement(12m, 12m, 18m, 0m, "Card");

            var receipt = await _service.GenerateSalePrintAsync(sale, settlement);

            Assert.Contains($"Paid: {Format(12m)}", receipt);
            Assert.Contains("Payment method: Card", receipt);
            Assert.Contains($"Balance due: {Format(18m)}", receipt);
            Assert.DoesNotContain("Cash received:", receipt);
            Assert.DoesNotContain("Change due:", receipt);
        }

        [Fact]
        public async Task GenerateSalePrintAsync_ExactNonCashPayment_DoesNotShowCashChange()
        {
            var sale = new Sale { TotalAmount = 25m };
            var settlement = new SaleReceiptSettlement(25m, 25m, 0m, 0m, "Mobile");

            var receipt = await _service.GenerateSalePrintAsync(sale, settlement);

            Assert.Contains($"Paid: {Format(25m)}", receipt);
            Assert.Contains("Payment method: Mobile", receipt);
            Assert.Contains($"Balance due: {Format(0m)}", receipt);
            Assert.DoesNotContain("Cash received:", receipt);
            Assert.DoesNotContain("Change due:", receipt);
        }

        [Fact]
        public async Task GenerateSalePrintAsync_UsesWalkInAndProductIdFallbacks()
        {
            var sale = new Sale
            {
                Id = 7,
                SaleDate = new DateTime(2026, 11, 27, 9, 0, 0),
                TotalAmount = 0m,
                SaleDetails = new List<SaleDetail>
                {
                    new() { ProductId = 88, Quantity = 1, UnitPrice = 0m }
                }
            };

            var receipt = await _service.GenerateSalePrintAsync(sale);

            Assert.Contains("Invoice: Sale #7", receipt);
            Assert.Contains("Customer: Walk-in", receipt);
            Assert.Contains("Product #88", receipt);
            Assert.Contains($"Total: {Format(0m)}", receipt);
        }

        [Fact]
        public async Task GenerateSalePrintAsync_NullSale_ThrowsArgumentNullException()
        {
            await Assert.ThrowsAsync<ArgumentNullException>(
                () => _service.GenerateSalePrintAsync(null!));
        }

        [Fact]
        public void AddApplication_RegistersSalePrintService()
        {
            var services = new ServiceCollection();
            services.AddApplication(new ConfigurationBuilder().Build());

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();

            Assert.IsType<SalePrintService>(
                scope.ServiceProvider.GetRequiredService<ISalePrintService>());
        }

        private static string Format(decimal amount)
        {
            return amount.ToString("N2", CultureInfo.CurrentCulture);
        }
    }
}
