using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Cloud sync settings (appsettings "Sync" section). No endpoint
    /// configured = sync disabled: the worker idles and the POS keeps
    /// working fully offline, events accumulating in the local outbox.
    /// </summary>
    public sealed class SyncOptions
    {
        public const string SectionName = "Sync";

        /// <summary>Cloud ingest endpoint, e.g. https://sync.example.com/events.</summary>
        public string? Endpoint { get; set; }

        /// <summary>Device/tenant token sent as a Bearer header when set.</summary>
        public string? DeviceToken { get; set; }

        public int BatchSize { get; set; } = 100;

        public bool IsConfigured => !string.IsNullOrWhiteSpace(Endpoint);
    }

    /// <summary>
    /// Transport seam so the worker can be tested without a network and
    /// the cloud protocol can evolve. Implementations must throw on
    /// failure; returning means the server accepted the event.
    /// </summary>
    public interface ISyncTransport
    {
        Task SendAsync(SyncOutboxEvent outboxEvent, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// HTTP transport: POSTs one JSON envelope per event. The server is
    /// expected to deduplicate on (tenantId, eventId), so retries after
    /// a lost response are safe.
    /// </summary>
    public sealed class HttpSyncTransport : ISyncTransport
    {
        private static readonly HttpClient SharedClient = new()
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        private readonly SyncOptions _options;
        private readonly HttpClient _client;

        public HttpSyncTransport(IOptions<SyncOptions> options)
            : this(options, SharedClient)
        {
        }

        internal HttpSyncTransport(IOptions<SyncOptions> options, HttpClient client)
        {
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
            _client = client ?? throw new ArgumentNullException(nameof(client));
        }

        public async Task SendAsync(
            SyncOutboxEvent outboxEvent, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(outboxEvent);
            if (!_options.IsConfigured)
                throw new InvalidOperationException("Sync endpoint is not configured.");

            var envelope = JsonSerializer.Serialize(new
            {
                eventId = outboxEvent.EventId,
                tenantId = outboxEvent.TenantId,
                eventType = outboxEvent.EventType,
                aggregateType = outboxEvent.AggregateType,
                aggregateId = outboxEvent.AggregateId,
                payload = JsonDocument.Parse(
                    string.IsNullOrWhiteSpace(outboxEvent.PayloadJson)
                        ? "{}" : outboxEvent.PayloadJson).RootElement
            });

            using var request = new HttpRequestMessage(HttpMethod.Post, _options.Endpoint)
            {
                Content = new StringContent(envelope, Encoding.UTF8, "application/json")
            };
            if (!string.IsNullOrWhiteSpace(_options.DeviceToken))
            {
                request.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", _options.DeviceToken);
            }

            using var response = await _client.SendAsync(request, cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException(
                    $"Sync endpoint returned {(int)response.StatusCode} {response.ReasonPhrase}.");
            }
        }
    }

    public sealed record SyncRunResult(
        bool Enabled, int Attempted, int Sent, int Failed, string? Note);

    public interface ISyncWorkerService
    {
        /// <summary>True when a cloud endpoint is configured.</summary>
        bool IsEnabled { get; }

        /// <summary>
        /// Drain one batch of due outbox events. With no endpoint
        /// configured this is a no-op (Enabled=false) — events stay
        /// queued locally and nothing is marked sent or failed.
        /// </summary>
        Task<SyncRunResult> RunOnceAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Local sync worker foundation: drains the offline outbox to the
    /// cloud endpoint when one is configured, marking each event sent
    /// or failed (the outbox service owns backoff/Dead handling). One
    /// event failing never blocks the rest of the batch. Scheduling
    /// (timer/background loop) is the host's job; this service is the
    /// single testable unit of work. See docs/OFFLINE-SYNC-DESIGN.md.
    /// </summary>
    public sealed class SyncWorkerService : ISyncWorkerService
    {
        private readonly ISyncOutboxService _outbox;
        private readonly ISyncTransport _transport;
        private readonly SyncOptions _options;

        public SyncWorkerService(
            ISyncOutboxService outbox, ISyncTransport transport,
            IOptions<SyncOptions> options)
        {
            _outbox = outbox ?? throw new ArgumentNullException(nameof(outbox));
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        }

        public bool IsEnabled => _options.IsConfigured;

        public async Task<SyncRunResult> RunOnceAsync(
            CancellationToken cancellationToken = default)
        {
            if (!IsEnabled)
            {
                return new SyncRunResult(false, 0, 0, 0,
                    "Sync endpoint not configured; outbox events stay queued locally.");
            }

            var batchSize = Math.Clamp(_options.BatchSize, 1, 1000);
            IReadOnlyList<SyncOutboxEvent> due = await _outbox
                .GetDueAsync(batchSize, cancellationToken).ConfigureAwait(false);

            var sent = 0;
            var failed = 0;
            foreach (var outboxEvent in due)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    await _transport.SendAsync(outboxEvent, cancellationToken)
                        .ConfigureAwait(false);
                    await _outbox.MarkSentAsync(outboxEvent, cancellationToken)
                        .ConfigureAwait(false);
                    sent++;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    await _outbox.MarkFailedAsync(outboxEvent, ex.Message, cancellationToken)
                        .ConfigureAwait(false);
                    failed++;
                }
            }

            return new SyncRunResult(true, due.Count, sent, failed, null);
        }
    }
}
