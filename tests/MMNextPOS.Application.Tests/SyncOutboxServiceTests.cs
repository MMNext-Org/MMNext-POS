using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class SyncOutboxServiceTests
    {
        private readonly FakeOutboxRepo _repo = new();

        private SyncOutboxService CreateService() => new(_repo);

        [Fact]
        public async Task EnqueueSale_CreatesPendingEventWithJsonPayload()
        {
            var sale = new Sale
            {
                Id = 42,
                InvoiceNo = "INV-001",
                CustomerId = 7,
                LocationId = 1,
                SubTotal = 10000m,
                DiscountAmount = 500m,
                TaxAmount = 475m,
                NetAmount = 9975m,
                PaidAmount = 10000m,
                PaymentMethod = "Cash",
                Status = "Completed"
            };

            var evt = await CreateService().EnqueueSaleAsync(sale);

            Assert.Equal(SyncEventTypes.SaleCompleted, evt.EventType);
            Assert.Equal("Sale", evt.AggregateType);
            Assert.Equal(42, evt.AggregateId);
            Assert.Equal("Pending", evt.Status);
            Assert.False(string.IsNullOrWhiteSpace(evt.EventId));
            Assert.Contains("\"invoiceNo\":\"INV-001\"", evt.PayloadJson);
            Assert.Contains("\"netAmount\":9975", evt.PayloadJson);
        }

        [Fact]
        public async Task Enqueue_SameEventId_IsIdempotent()
        {
            var service = CreateService();
            var first = await service.EnqueueAsync("SaleCompleted", "Sale", 1, new { Id = 1 }, eventId: "evt-1");
            var second = await service.EnqueueAsync("SaleCompleted", "Sale", 1, new { Id = 1 }, eventId: "evt-1");

            Assert.Equal(first.Id, second.Id);
            Assert.Single(_repo.Items);
        }

        [Fact]
        public async Task MarkFailed_AppliesBackoff_ThenDeadAfterMaxAttempts()
        {
            var service = CreateService();
            var evt = await service.EnqueueAsync("SaleCompleted", "Sale", 1, new { Id = 1 });

            await service.MarkFailedAsync(evt, "network down");
            Assert.Equal("Failed", evt.Status);
            Assert.Equal(1, evt.Attempts);
            Assert.NotNull(evt.NextAttemptAt);
            Assert.True(evt.NextAttemptAt > DateTime.UtcNow);
            Assert.Equal("network down", evt.LastError);

            for (var i = 1; i < SyncOutboxService.MaxAttempts; i++)
                await service.MarkFailedAsync(evt, "still down");

            Assert.Equal("Dead", evt.Status);
            Assert.Null(evt.NextAttemptAt);
            Assert.Equal(SyncOutboxService.MaxAttempts, evt.Attempts);
        }

        [Fact]
        public async Task MarkSent_ClearsErrorAndSchedule()
        {
            var service = CreateService();
            var evt = await service.EnqueueAsync("StockMovementRecorded", "StockMovement", 9, new { Id = 9 });
            await service.MarkFailedAsync(evt, "timeout");
            await service.MarkSentAsync(evt);

            Assert.Equal("Sent", evt.Status);
            Assert.NotNull(evt.SentAt);
            Assert.Null(evt.NextAttemptAt);
            Assert.Null(evt.LastError);
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(2, 5)]
        [InlineData(3, 15)]
        [InlineData(4, 60)]
        [InlineData(9, 360)]
        public void BackoffForAttempt_MatchesSchedule(int attempt, int expectedMinutes)
        {
            Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), SyncOutboxService.BackoffForAttempt(attempt));
        }

        private sealed class FakeOutboxRepo : ISyncOutboxRepository
        {
            private int _nextId = 1;
            public List<SyncOutboxEvent> Items { get; } = new();

            public Task<SyncOutboxEvent> AddAsync(SyncOutboxEvent entity, CancellationToken cancellationToken = default)
            {
                entity.Id = _nextId++;
                Items.Add(entity);
                return Task.FromResult(entity);
            }

            public Task UpdateAsync(SyncOutboxEvent entity, CancellationToken cancellationToken = default)
                => Task.CompletedTask;

            public Task DeleteAsync(int id, CancellationToken cancellationToken = default)
                => Task.CompletedTask;

            public Task<SyncOutboxEvent?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
                => Task.FromResult(Items.FirstOrDefault(i => i.Id == id));

            public Task<IReadOnlyList<SyncOutboxEvent>> GetAllAsync(CancellationToken cancellationToken = default)
                => Task.FromResult<IReadOnlyList<SyncOutboxEvent>>(Items.ToList());

            public Task<PagedResult<SyncOutboxEvent>> GetPageAsync(int page, int pageSize, CancellationToken cancellationToken = default)
                => Task.FromResult(new PagedResult<SyncOutboxEvent> { Items = Items, TotalCount = Items.Count });

            public Task<IReadOnlyList<SyncOutboxEvent>> GetDueAsync(DateTime nowUtc, int batchSize, CancellationToken cancellationToken = default)
                => Task.FromResult<IReadOnlyList<SyncOutboxEvent>>(Items
                    .Where(i => (i.Status == "Pending" || i.Status == "Failed")
                                && (i.NextAttemptAt == null || i.NextAttemptAt <= nowUtc))
                    .Take(batchSize)
                    .ToList());

            public Task<SyncOutboxEvent?> GetByEventIdAsync(string eventId, CancellationToken cancellationToken = default)
                => Task.FromResult(Items.FirstOrDefault(i => i.EventId == eventId));
        }
    }
}
