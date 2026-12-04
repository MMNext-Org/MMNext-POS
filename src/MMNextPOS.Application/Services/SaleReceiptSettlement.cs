namespace MMNextPOS.Application.Services;

/// <summary>Normalized settlement values used to print a completed sale receipt.</summary>
public sealed record SaleReceiptSettlement(
    decimal AmountTendered,
    decimal AmountPaid,
    decimal BalanceDue,
    decimal ChangeDue,
    string PaymentMethod);
