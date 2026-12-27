using System;
using System.ComponentModel.DataAnnotations;

namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// Append-only offline-sync outbox event. Business writes (sale, stock
    /// movement, return) enqueue an event in the same local database; a
    /// future sync worker pushes Pending events to the cloud endpoint and
    /// marks them Sent. Events are never edited after enqueue except for
    /// sync-state fields (Status, Attempts, NextAttemptAt, LastError,
    /// SentAt), so the local POS keeps working fully offline.
    /// Status: Pending, Sent, Failed (retryable), Dead (gave up).
    /// </summary>
    public class SyncOutboxEvent : EntityBase
    {
        /// <summary>Client-generated idempotency key (GUID), unique per tenant.</summary>
        [Required]
        [MaxLength(64)]
        public string EventId { get; set; } = string.Empty;

        /// <summary>Event type, e.g. SaleCompleted, StockMovementRecorded, SaleReturned.</summary>
        [Required]
        [MaxLength(100)]
        public string EventType { get; set; } = string.Empty;

        /// <summary>Aggregate kind, e.g. Sale, StockMovement, SalesReturn.</summary>
        [Required]
        [MaxLength(100)]
        public string AggregateType { get; set; } = string.Empty;

        public int AggregateId { get; set; }

        /// <summary>JSON payload snapshot of the aggregate at enqueue time.</summary>
        [Required]
        public string PayloadJson { get; set; } = string.Empty;

        [MaxLength(20)]
        public string Status { get; set; } = "Pending";

        public int Attempts { get; set; }

        public DateTime? NextAttemptAt { get; set; }

        [MaxLength(1000)]
        public string? LastError { get; set; }

        public DateTime? SentAt { get; set; }
    }
}
