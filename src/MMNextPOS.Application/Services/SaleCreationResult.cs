using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services;

/// <summary>Committed sale data and its formatted receipt content for the cashier.</summary>
public sealed record SaleCreationResult(Sale Sale, string ReceiptText);
