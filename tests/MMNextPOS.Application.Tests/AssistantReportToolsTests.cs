using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class AssistantReportToolsTests
    {
        private static readonly DateTime AsOf = new(2026, 12, 22);

        private static AssistantQuery Query(AssistantIntent intent)
            => new(intent, new DateTime(2026, 12, 1), AsOf);

        private static Sale Sale(int id, int customerId, DateTime date, decimal net)
            => new()
            {
                Id = id,
                CustomerId = customerId,
                SaleDate = date,
                NetAmount = net,
                DiscountAmount = 100m,
                TaxAmount = 50m,
                Status = "Completed"
            };

        private static SaleDetail Detail(int saleId, int productId, int qty, decimal lineTotal)
            => new()
            {
                SaleId = saleId,
                ProductId = productId,
                Quantity = qty,
                UnitPrice = qty == 0 ? 0 : lineTotal / qty,
                LineTotal = lineTotal
            };

        private static Mock<ISalesService> SalesMock(
            IReadOnlyList<Sale> sales, IReadOnlyDictionary<int, IReadOnlyList<SaleDetail>> details)
        {
            var mock = new Mock<ISalesService>();
            mock.Setup(s => s.GetAllAsync(
                    It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<int?>(),
                    It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(sales);
            mock.Setup(s => s.GetSaleDetailsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int id, CancellationToken _) =>
                    details.TryGetValue(id, out var list) ? list : Array.Empty<SaleDetail>());
            return mock;
        }

        private static Mock<IProductService> ProductsMock(IReadOnlyList<Product> products)
        {
            var mock = new Mock<IProductService>();
            mock.Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(products);
            return mock;
        }

        [Fact]
        public async Task TopProducts_AggregatesQtyAndRevenueFromSaleDetails()
        {
            var sales = new[] { Sale(1, 1, AsOf, 3000m), Sale(2, 1, AsOf, 2000m) };
            var details = new Dictionary<int, IReadOnlyList<SaleDetail>>
            {
                [1] = new[] { Detail(1, 10, 3, 3000m) },
                [2] = new[] { Detail(2, 10, 2, 2000m), Detail(2, 11, 9, 900m) }
            };
            var products = ProductsMock(new[]
            {
                new Product { Id = 10, Name = "Widget", Price = 1000m, IsActive = true },
                new Product { Id = 11, Name = "Gadget", Price = 100m, IsActive = true }
            });
            var tool = new TopProductsAssistantTool(SalesMock(sales, details).Object, products.Object);

            var rows = await tool.RunAsync(Query(AssistantIntent.TopProducts));

            Assert.Equal("Gadget", rows[0].Label);
            Assert.Contains(rows[0].Figures, f => f.Value == "9");
            Assert.Equal("Widget", rows[1].Label);
            Assert.Contains(rows[1].Figures, f => f.Value == "5");
            Assert.Contains(rows[1].Figures, f => f.Value == "5,000");
        }

        [Fact]
        public async Task SalesSummary_TotalsComeFromSales()
        {
            var sales = new[] { Sale(1, 1, AsOf, 3000m), Sale(2, 1, AsOf, 1000m) };
            var tool = new SalesSummaryAssistantTool(
                SalesMock(sales, new Dictionary<int, IReadOnlyList<SaleDetail>>()).Object);

            var rows = await tool.RunAsync(Query(AssistantIntent.SalesSummary));

            var figures = rows.Single().Figures;
            Assert.Contains(figures, f => f.Value == "2");
            Assert.Contains(figures, f => f.Value == "4,000");
            Assert.Contains(figures, f => f.Value == "2,000"); // average basket
        }

        [Fact]
        public async Task LowStock_UsesForecastReorderSuggestions()
        {
            // 10/day for the last 28 days, only 20 left -> reorder needed.
            var sales = Enumerable.Range(0, 28)
                .Select(i => Sale(i + 1, 1, AsOf.AddDays(-i), 10000m)).ToList();
            var details = sales.ToDictionary(
                s => s.Id,
                s => (IReadOnlyList<SaleDetail>)new[] { Detail(s.Id, 10, 10, 10000m) });
            var products = ProductsMock(new[]
            {
                new Product { Id = 10, Name = "Widget", Price = 1000m, StockQuantity = 20, IsActive = true },
                new Product { Id = 11, Name = "Plenty", Price = 100m, StockQuantity = 9999, IsActive = true }
            });
            var tool = new LowStockAssistantTool(
                SalesMock(sales, details).Object, products.Object, new DemandForecastService());

            var rows = await tool.RunAsync(Query(AssistantIntent.LowStock));

            var row = Assert.Single(rows);
            Assert.Equal("Widget", row.Label);
            Assert.Contains(row.Figures, f => f.Value == "20");
        }

        [Fact]
        public async Task SlowMoving_UsesSalePlanSuggestions()
        {
            var products = ProductsMock(new[]
            {
                new Product { Id = 10, Name = "DeadStock", Price = 1000m, StockQuantity = 50, IsActive = true }
            });
            var tool = new SlowMovingAssistantTool(
                SalesMock(Array.Empty<Sale>(), new Dictionary<int, IReadOnlyList<SaleDetail>>()).Object,
                products.Object,
                new SalePlanService(new DemandForecastService()));

            var rows = await tool.RunAsync(Query(AssistantIntent.SlowMoving));

            var row = Assert.Single(rows);
            Assert.Equal("DeadStock", row.Label);
            Assert.Contains(row.Figures, f => f.Value == "50,000"); // tied-up capital
        }

        [Fact]
        public async Task SlowMoving_MarginCapUsesProductCostPrice()
        {
            // Dead stock, thin margin: clearance 25% would sell at 750,
            // below cost 900 + 5% margin, so the cap limits it to 5.5%.
            var products = ProductsMock(new[]
            {
                new Product
                {
                    Id = 10, Name = "ThinMargin", CategoryId = 3, Price = 1000m,
                    CostPrice = 900m, StockQuantity = 50, IsActive = true
                }
            });
            var tool = new SlowMovingAssistantTool(
                SalesMock(Array.Empty<Sale>(), new Dictionary<int, IReadOnlyList<SaleDetail>>()).Object,
                products.Object,
                new SalePlanService(new DemandForecastService()));

            var rows = await tool.RunAsync(Query(AssistantIntent.SlowMoving));

            var row = Assert.Single(rows);
            Assert.Contains(row.Figures, f => f.Value == "5.5"); // capped discount %
            Assert.Contains(row.Figures, f => f.Value == "945"); // promo price
        }

        [Fact]
        public async Task Outstanding_UsesAgeingWithCustomerNames()
        {
            var outstanding = new Mock<IOutstandingService>();
            outstanding.Setup(o => o.GetCustomerAgeingAsync(
                    It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new CustomerAgeingEntry { CustomerId = 1, CurrentBalance = 5000m, Days90Plus = 1000m },
                    new CustomerAgeingEntry { CustomerId = 2 }
                });
            var customers = new Mock<ICustomerService>();
            customers.Setup(c => c.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new Customer { Id = 1, Name = "Aung Aung", IsActive = true },
                    new Customer { Id = 2, Name = "Su Su", IsActive = true }
                });
            var tool = new OutstandingAssistantTool(outstanding.Object, customers.Object);

            var rows = await tool.RunAsync(Query(AssistantIntent.Outstanding));

            var row = Assert.Single(rows);
            Assert.Equal("Aung Aung", row.Label);
            Assert.Contains(row.Figures, f => f.Value == "6,000");
        }

        [Fact]
        public async Task CustomerSegments_SummarizesSegments()
        {
            var sales = Enumerable.Range(0, 5)
                .Select(i => Sale(i + 1, 1, AsOf.AddDays(-i * 7), 100000m)).ToList();
            var customers = new Mock<ICustomerService>();
            customers.Setup(c => c.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new Customer { Id = 1, Name = "Big Buyer", IsActive = true },
                    new Customer { Id = 2, Name = "Never Bought", IsActive = true }
                });
            var tool = new CustomerSegmentsAssistantTool(
                SalesMock(sales, new Dictionary<int, IReadOnlyList<SaleDetail>>()).Object,
                customers.Object,
                new CustomerSegmentationService());

            var rows = await tool.RunAsync(Query(AssistantIntent.CustomerSegments));

            Assert.Contains(rows, r => r.Figures.Any(f => f.Value == "500,000"));
        }

        [Fact]
        public async Task Assistant_WithRealTools_AnswersInBurmese()
        {
            var sales = new[] { Sale(1, 1, AsOf, 3000m) };
            var details = new Dictionary<int, IReadOnlyList<SaleDetail>>
            {
                [1] = new[] { Detail(1, 10, 3, 3000m) }
            };
            var products = ProductsMock(new[]
            {
                new Product { Id = 10, Name = "Widget", Price = 1000m, IsActive = true }
            });
            var assistant = new BurmeseAssistantService(
                new IAssistantReportTool[]
                {
                    new TopProductsAssistantTool(SalesMock(sales, details).Object, products.Object)
                },
                new NullAiProvider());

            var answer = await assistant.AskAsync("ဒီလ အရောင်းရဆုံး ပစ္စည်း ဘာလဲ", AsOf);

            Assert.Equal(AssistantIntent.TopProducts, answer.Intent);
            Assert.Contains("Widget", answer.BurmeseText);
            Assert.Contains("3,000", answer.BurmeseText);
        }
    }

    public class SyncWorkerServiceTests
    {
        private sealed class FakeTransport : ISyncTransport
        {
            public List<string> SentIds { get; } = new();
            public HashSet<string> FailIds { get; } = new();

            public Task SendAsync(SyncOutboxEvent outboxEvent, CancellationToken cancellationToken = default)
            {
                if (FailIds.Contains(outboxEvent.EventId))
                    throw new InvalidOperationException("network down");
                SentIds.Add(outboxEvent.EventId);
                return Task.CompletedTask;
            }
        }

        private static SyncOutboxEvent Event(string id)
            => new() { EventId = id, EventType = "SaleCompleted", Status = "Pending" };

        private static (SyncWorkerService Worker, Mock<ISyncOutboxService> Outbox) Create(
            SyncOptions options, FakeTransport transport, IReadOnlyList<SyncOutboxEvent> due)
        {
            var outbox = new Mock<ISyncOutboxService>();
            outbox.Setup(o => o.GetDueAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(due);
            outbox.Setup(o => o.MarkSentAsync(It.IsAny<SyncOutboxEvent>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            outbox.Setup(o => o.MarkFailedAsync(
                    It.IsAny<SyncOutboxEvent>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            var worker = new SyncWorkerService(outbox.Object, transport, Options.Create(options));
            return (worker, outbox);
        }

        [Fact]
        public async Task RunOnce_NoEndpoint_IdlesWithoutTouchingOutbox()
        {
            var transport = new FakeTransport();
            var (worker, outbox) = Create(new SyncOptions(), transport, new[] { Event("a") });

            var result = await worker.RunOnceAsync();

            Assert.False(worker.IsEnabled);
            Assert.False(result.Enabled);
            Assert.Equal(0, result.Attempted);
            outbox.Verify(
                o => o.GetDueAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.Empty(transport.SentIds);
        }

        [Fact]
        public async Task RunOnce_WithEndpoint_SendsDueEventsAndMarksSent()
        {
            var transport = new FakeTransport();
            var (worker, outbox) = Create(
                new SyncOptions { Endpoint = "https://sync.example.com/events" },
                transport, new[] { Event("a"), Event("b") });

            var result = await worker.RunOnceAsync();

            Assert.True(result.Enabled);
            Assert.Equal(2, result.Sent);
            Assert.Equal(0, result.Failed);
            Assert.Equal(new[] { "a", "b" }, transport.SentIds);
            outbox.Verify(
                o => o.MarkSentAsync(It.IsAny<SyncOutboxEvent>(), It.IsAny<CancellationToken>()),
                Times.Exactly(2));
        }

        [Fact]
        public async Task RunOnce_OneFailure_DoesNotBlockBatch()
        {
            var transport = new FakeTransport();
            transport.FailIds.Add("a");
            var (worker, outbox) = Create(
                new SyncOptions { Endpoint = "https://sync.example.com/events" },
                transport, new[] { Event("a"), Event("b") });

            var result = await worker.RunOnceAsync();

            Assert.Equal(1, result.Sent);
            Assert.Equal(1, result.Failed);
            outbox.Verify(
                o => o.MarkFailedAsync(
                    It.Is<SyncOutboxEvent>(e => e.EventId == "a"),
                    It.Is<string>(m => m.Contains("network down")),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }
    }
}
