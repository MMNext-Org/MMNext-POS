using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Immutable cashier submission state. Every attempt gets fresh mutable DTOs but
    /// carries the same request key and the exact same business values.
    /// </summary>
    public sealed class SaleSubmissionSnapshot
    {
        private readonly Sale _sale;
        private readonly SaleDetail[] _details;
        private readonly SalePaymentRequest _payment;

        public string RequestKey { get; }

        public SaleSubmissionSnapshot(Sale sale, IEnumerable<SaleDetail> details, SalePaymentRequest payment)
        {
            ArgumentNullException.ThrowIfNull(sale);
            ArgumentNullException.ThrowIfNull(details);
            ArgumentNullException.ThrowIfNull(payment);

            var suppliedKey = sale.RequestKey;
            if (suppliedKey is null)
            {
                RequestKey = Guid.NewGuid().ToString("N");
            }
            else if (Guid.TryParse(suppliedKey, out var parsedKey) && parsedKey != Guid.Empty)
            {
                RequestKey = parsedKey.ToString("N");
            }
            else
            {
                throw new ArgumentException("Sale request key must be a non-empty GUID.", nameof(sale));
            }

            _sale = CloneSale(sale);
            _sale.RequestKey = RequestKey;
            _sale.RequestHash = null;
            _sale.ReceiptText = null;
            _details = details.Select(CloneSaleDetail).ToArray();
            if (_details.Length == 0)
            {
                throw new ArgumentException("A sale submission must contain at least one line item.", nameof(details));
            }
            _payment = ClonePayment(payment);
        }

        public SaleSubmissionAttempt CreateAttempt()
        {
            var details = Array.AsReadOnly(_details.Select(CloneSaleDetail).ToArray());
            return new SaleSubmissionAttempt(CloneSale(_sale), details, ClonePayment(_payment));
        }

        private static Sale CloneSale(Sale sale) => new()
        {
            Id = sale.Id,
            CreatedAt = sale.CreatedAt,
            UpdatedAt = sale.UpdatedAt,
            CreatedBy = sale.CreatedBy,
            UpdatedBy = sale.UpdatedBy,
            IsDeleted = sale.IsDeleted,
            CustomerId = sale.CustomerId,
            CustomerName = sale.CustomerName,
            SaleDate = sale.SaleDate,
            TotalAmount = sale.TotalAmount,
            Status = sale.Status,
            LocationId = sale.LocationId,
            InvoiceNo = sale.InvoiceNo,
            RequestKey = sale.RequestKey
        };

        private static SaleDetail CloneSaleDetail(SaleDetail detail) => new()
        {
            Id = detail.Id,
            SaleId = detail.SaleId,
            ProductId = detail.ProductId,
            Quantity = detail.Quantity,
            UnitPrice = detail.UnitPrice,
            DiscountAmount = detail.DiscountAmount,
            TaxAmount = detail.TaxAmount,
            LineTotal = detail.LineTotal,
            DiscountPercentage = detail.DiscountPercentage,
            Product = detail.Product is null
                ? null
                : new Product
                {
                    Id = detail.Product.Id,
                    Name = detail.Product.Name,
                    Sku = detail.Product.Sku
                }
        };

        private static SalePaymentRequest ClonePayment(SalePaymentRequest payment) => new()
        {
            AmountTendered = payment.AmountTendered,
            Method = payment.Method,
            ReferenceNo = payment.ReferenceNo
        };
    }

    public sealed record SaleSubmissionAttempt(
        Sale Sale,
        IReadOnlyList<SaleDetail> Details,
        SalePaymentRequest Payment);
}
