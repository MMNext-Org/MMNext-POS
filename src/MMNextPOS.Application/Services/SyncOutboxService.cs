using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public static class SyncEventTypes
    {
        public const string SaleCompleted = "SaleCompleted";
        public const string SaleReturned = "SaleReturned";
        public const string StockMovementRecorded = "StockMovementRecorded";
    }

    public interface ISyncOutboxService
    {
        Task<SyncOutboxEvent> EnqueueAsync(string eventType, string aggregateType, int aggregateId, object payload, string? eventId = null, CancellationToken cancellationToken = default);
        Task<SyncOutboxEvent> EnqueueSaleAsync(Sale sale, CancellationToken cancellationToken = default);
        Task<SyncOutboxEvent> EnqueueSaleReturnAsync(SalesReturn saleReturn, CancellationToken cancellationToken = default);
        Task<SyncOutboxEvent> EnqueueStockMovementAsync(StockMovement movement, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<SyncOutboxEvent>> GetDueAsync(int batchSize = 100, CancellationToken cancellationToken = default);
        Task MarkSentAsync(SyncOutboxEvent outboxEvent, CancellationToken cancellationToken = default);
        Task MarkFailedAsync(SyncOutboxEvent outboxEvent, string error, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Local offline-sync outbox. Business writes enqueue an append-only
    /// event (JSON snapshot) in the local database; no cloud endpoint is
    /// contacted here, so the POS works fully offline. A future sync
    /// worker drains GetDueAsync, pushes to the cloud, and reports back
    /// via MarkSentAsync/MarkFailedAsync (exponential backoff, then Dead).
    ///
    /// Enqueue is idempotent per EventId: re-enqueueing the same client
    /// event returns the existing row instead of duplicating it. Sale and
    /// stock events are append-only facts, so sync conflicts are minimal:
    /// stock on the server is the sum of movements, never last-write-wins.
    /// See docs/OFFLINE-SYNC-DESIGN.md.
    /// </summary>
    public sealed class SyncOutboxService : ISyncOutboxService
    {
        public const int MaxAttempts = 8;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private readonly ISyncOutboxRepository _outbox;

        public SyncOutboxService(ISyncOutboxRepository outbox)
        {
            _outbox = outbox ?? throw new ArgumentNullException(nameof(outbox));
        }

        public async Task<SyncOutboxEvent> EnqueueAsync(
            string eventType, string aggregateType, int aggregateId, object payload,
            string? eventId = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(eventType))
                throw new ArgumentException("Event type is required.", nameof(eventType));
            if (string.IsNullOrWhiteSpace(aggregateType))
                throw new ArgumentException("Aggregate type is required.", nameof(aggregateType));
            ArgumentNullException.ThrowIfNull(payload);

            var id = string.IsNullOrWhiteSpace(eventId) ? Guid.NewGuid().ToString("N") : eventId.Trim();
            var existing = await _outbox.GetByEventIdAsync(id, cancellationToken).ConfigureAwait(false);
            if (existing != null)
                return existing;

            return await _outbox.AddAsync(new SyncOutboxEvent
            {
                EventId = id,
                EventType = eventType.Trim(),
                AggregateType = aggregateType.Trim(),
                AggregateId = aggregateId,
                PayloadJson = JsonSerializer.Serialize(payload, JsonOptions),
                Status = "Pending",
                Attempts = 0,
                NextAttemptAt = null
            }, cancellationToken).ConfigureAwait(false);
        }

        public Task<SyncOutboxEvent> EnqueueSaleAsync(Sale sale, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(sale);
            return EnqueueAsync(SyncEventTypes.SaleCompleted, "Sale", sale.Id, new
            {
                sale.Id,
                sale.InvoiceNo,
                sale.CustomerId,
                sale.LocationId,
                sale.SaleDate,
                sale.SubTotal,
                sale.DiscountAmount,
                sale.TaxAmount,
                sale.NetAmount,
                sale.PaidAmount,
                sale.PaymentMethod,
                sale.Status
            }, cancellationToken: cancellationToken);
        }

        public Task<SyncOutboxEvent> EnqueueSaleReturnAsync(SalesReturn saleReturn, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(saleReturn);
            return EnqueueAsync(SyncEventTypes.SaleReturned, "SalesReturn", saleReturn.Id, new
            {
                saleReturn.Id,
                saleReturn.ReturnNo,
                saleReturn.SaleId,
                saleReturn.CustomerId,
                saleReturn.ReturnDate,
                saleReturn.TotalAmount,
                saleReturn.Reason,
                saleReturn.Status
            }, cancellationToken: cancellationToken);
        }

        public Task<SyncOutboxEvent> EnqueueStockMovementAsync(StockMovement movement, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(movement);
            return EnqueueAsync(SyncEventTypes.StockMovementRecorded, "StockMovement", movement.Id, new
            {
                movement.Id,
                movement.MovementNo,
                movement.MovementType,
                movement.ReasonCode,
                movement.MovementDate,
                movement.LocationId,
                movement.FromLocationId,
                movement.ToLocationId
            }, cancellationToken: cancellationToken);
        }

        public Task<IReadOnlyList<SyncOutboxEvent>> GetDueAsync(int batchSize = 100, CancellationToken cancellationToken = default)
            => _outbox.GetDueAsync(DateTime.UtcNow, batchSize, cancellationToken);

        public async Task MarkSentAsync(SyncOutboxEvent outboxEvent, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(outboxEvent);
            outboxEvent.Status = "Sent";
            outboxEvent.SentAt = DateTime.UtcNow;
            outboxEvent.NextAttemptAt = null;
            outboxEvent.LastError = null;
            await _outbox.UpdateAsync(outboxEvent, cancellationToken).ConfigureAwait(false);
        }

        public async Task MarkFailedAsync(SyncOutboxEvent outboxEvent, string error, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(outboxEvent);
            outboxEvent.Attempts++;
            outboxEvent.LastError = string.IsNullOrWhiteSpace(error)
                ? "Unknown sync error"
                : error.Length > 1000 ? error[..1000] : error;
            if (outboxEvent.Attempts >= MaxAttempts)
            {
                outboxEvent.Status = "Dead";
                outboxEvent.NextAttemptAt = null;
            }
            else
            {
                outboxEvent.Status = "Failed";
                outboxEvent.NextAttemptAt = DateTime.UtcNow.Add(BackoffForAttempt(outboxEvent.Attempts));
            }
            await _outbox.UpdateAsync(outboxEvent, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>1m, 5m, 15m, 1h, then 6h cap.</summary>
        public static TimeSpan BackoffForAttempt(int attempt) => attempt switch
        {
            <= 1 => TimeSpan.FromMinutes(1),
            2 => TimeSpan.FromMinutes(5),
            3 => TimeSpan.FromMinutes(15),
            4 => TimeSpan.FromHours(1),
            _ => TimeSpan.FromHours(6)
        };
    }
}
