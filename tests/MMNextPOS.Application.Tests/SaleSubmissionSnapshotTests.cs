using System;
using System.Collections.Generic;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public sealed class SaleSubmissionSnapshotTests
    {
        [Fact]
        public void CreateAttempt_ReusesRequestKeyAndFrozenValuesWithoutSharingMutableObjects()
        {
            var saleDate = new DateTime(2026, 11, 28, 4, 15, 30, DateTimeKind.Utc);
            var sale = new Sale
            {
                CustomerId = 17,
                CustomerName = "Original Customer",
                SaleDate = saleDate,
                TotalAmount = 25m,
                Status = "Completed",
                LocationId = 4
            };
            var product = new Product { Id = 8, Name = "Original Product", Sku = "SKU-8" };
            var detail = new SaleDetail
            {
                ProductId = 8,
                Quantity = 2,
                UnitPrice = 12.50m,
                Product = product
            };
            var details = new List<SaleDetail> { detail };
            var payment = new SalePaymentRequest
            {
                AmountTendered = 25m,
                Method = "Cash",
                ReferenceNo = "REF-1"
            };

            var snapshot = new SaleSubmissionSnapshot(sale, details, payment);
            var requestKey = snapshot.RequestKey;
            Assert.Matches("^[0-9a-f]{32}$", requestKey);

            sale.CustomerName = "Changed Customer";
            detail.Quantity = 99;
            product.Name = "Changed Product";
            payment.AmountTendered = 1m;
            payment.Method = "Bank";

            var firstAttempt = snapshot.CreateAttempt();
            firstAttempt.Sale.CustomerId = 99;
            firstAttempt.Details[0].Quantity = 55;
            firstAttempt.Details[0].Product!.Name = "Attempt-only Product";
            firstAttempt.Payment.ReferenceNo = "ATTEMPT-ONLY";

            var retryAttempt = snapshot.CreateAttempt();

            Assert.Equal(requestKey, retryAttempt.Sale.RequestKey);
            Assert.Equal(17, retryAttempt.Sale.CustomerId);
            Assert.Equal("Original Customer", retryAttempt.Sale.CustomerName);
            Assert.Equal(saleDate, retryAttempt.Sale.SaleDate);
            Assert.Equal(2, retryAttempt.Details[0].Quantity);
            Assert.Equal("Original Product", retryAttempt.Details[0].Product!.Name);
            Assert.Equal(25m, retryAttempt.Payment.AmountTendered);
            Assert.Equal("Cash", retryAttempt.Payment.Method);
            Assert.Equal("REF-1", retryAttempt.Payment.ReferenceNo);
            Assert.NotSame(firstAttempt.Sale, retryAttempt.Sale);
            Assert.NotSame(firstAttempt.Details[0], retryAttempt.Details[0]);
            Assert.NotSame(firstAttempt.Details[0].Product, retryAttempt.Details[0].Product);
        }
    }
}
