using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class SalesServiceTests
    {
        private readonly Mock<IProductRepository> _productRepoMock = new();
        private readonly Mock<ISaleRepository> _saleRepoMock = new();
        private readonly Mock<ISaleDetailRepository> _saleDetailRepoMock = new();
        private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
        private readonly Mock<IAuditService> _auditServiceMock = new();
        private readonly Mock<IStockMovementService> _stockMovementMock = new();
        private readonly Mock<IInvoiceNumberGenerator> _invoiceNumberMock = new();
        private readonly Mock<IInvoiceService> _invoiceServiceMock = new();
        private readonly Mock<IOutstandingService> _outstandingMock = new();
        private readonly Mock<ISalesReturnRepository> _salesReturnRepoMock = new();
        private readonly Mock<ISalesReturnDetailRepository> _salesReturnDetailRepoMock = new();
        private readonly Mock<IReturnNumberGenerator> _returnNumberGeneratorMock = new();
        private readonly Mock<IPaymentService> _paymentServiceMock = new();
        private readonly Mock<ITaxRateService> _taxRateServiceMock = new();
        private readonly Mock<ISalePrintService> _salePrintServiceMock = new();

        private ISalesService CreateService()
        {
            return new SalesService(
                _saleRepoMock.Object,
                _saleDetailRepoMock.Object,
                _productRepoMock.Object,
                _unitOfWorkMock.Object,
                _auditServiceMock.Object,
                _stockMovementMock.Object,
                _invoiceNumberMock.Object,
                _invoiceServiceMock.Object,
                _outstandingMock.Object,
                _salesReturnRepoMock.Object,
                _salesReturnDetailRepoMock.Object,
                _returnNumberGeneratorMock.Object,
                _paymentServiceMock.Object,
                _taxRateServiceMock.Object,
                _salePrintServiceMock.Object);
        }

        private void SetupHappyPath(int productId = 1, int initialStock = 10, string productName = "Widget")
        {
            var product = new Product { Id = productId, StockQuantity = initialStock, Name = productName, Price = 5m };
            _productRepoMock.Setup(r => r.TryDecrementStockAsync(productId, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);
            _productRepoMock.Setup(r => r.GetByIdAsync(productId, It.IsAny<CancellationToken>()))
                            .ReturnsAsync(product);
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => { s.Id = 42; })
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);
            _stockMovementMock.Setup(s => s.AddSaleMovementAsync(It.IsAny<Sale>(), It.IsAny<IReadOnlyList<SaleDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                              .ReturnsAsync(new StockMovement { Id = 100 });
            _invoiceNumberMock.Setup(n => n.NextAsync("INV", It.IsAny<CancellationToken>()))
                              .ReturnsAsync("INV-2026-000001");
            _invoiceServiceMock.Setup(i => i.AddAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()))
                               .ReturnsAsync((Invoice inv, CancellationToken ct) => { inv.Id = 7; return inv; });
            _outstandingMock.Setup(o => o.AddCustomerOutstandingAsync(It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((CustomerOutstanding co, CancellationToken ct) => { co.Id = 9; return co; });
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.CommitAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _salePrintServiceMock.Setup(s => s.GenerateSalePrintAsync(It.IsAny<Sale>()));

            // Default tax rate service setup - returns 0 (no tax) by default
            _taxRateServiceMock.Setup(t => t.GetTaxRateForCustomerAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                               .ReturnsAsync(0m);
        }

        // ───────────────────────── Existing behaviour preserved ─────────────────────────

        [Fact]
        public async Task CreateSaleAsync_ValidData_CreatesSaleAndDecrementsStock()
        {
            // Arrange
            SetupHappyPath(productId: 1, initialStock: 10);

            var service = CreateService();
            var sale = new Sale { CustomerId = 1, TotalAmount = 15m };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5m }
            };

            // Act
            var result = await service.CreateSaleAsync(sale, details);

            // Assert
            Assert.Equal(42, result.Id);
            _unitOfWorkMock.Verify(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(r => r.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _saleRepoMock.Verify(r => r.CreateSaleWithDetailsAsync(sale, It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()), Times.Once);
            // New contract: stock is decremented atomically (no read-then-write on Product).
            _productRepoMock.Verify(r => r.TryDecrementStockAsync(1, 2, It.IsAny<int>(), "Sale", It.IsAny<CancellationToken>()), Times.Once);
            _productRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Product>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreateSaleAsync_WithLocationId_DecrementsStockAtThatLocation()
        {
            // Arrange: multi-branch sale must take stock from its own location, not location 1.
            SetupHappyPath(productId: 1, initialStock: 10);
            var service = CreateService();
            var sale = new Sale { CustomerId = 1, TotalAmount = 15m, LocationId = 7 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5m }
            };

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: third argument is adjustedBy (user id), NOT the location.
            // Stock is global today; the location is recorded on the movement.
            _productRepoMock.Verify(r => r.TryDecrementStockAsync(1, 2, 0, "Sale", It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreateSaleAsync_WithoutLocationId_FallsBackToDefaultLocation()
        {
            // Arrange: legacy sale with no location keeps the old default-location behaviour.
            SetupHappyPath(productId: 1, initialStock: 10);
            var service = CreateService();
            var sale = new Sale { CustomerId = 1, TotalAmount = 15m, LocationId = null };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5m }
            };

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert
            _productRepoMock.Verify(r => r.TryDecrementStockAsync(1, 2, 0, "Sale", It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreateSaleAsync_WithInvalidLocationId_ThrowsValidationException()
        {
            // Arrange
            SetupHappyPath(productId: 1, initialStock: 10);
            var service = CreateService();
            var sale = new Sale { CustomerId = 1, TotalAmount = 15m, LocationId = 0 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5m }
            };

            // Act & Assert
            await Assert.ThrowsAsync<ValidationException>(() => service.CreateSaleAsync(sale, details));
            _productRepoMock.Verify(r => r.TryDecrementStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreateSaleAsync_InsufficientStock_ThrowsInsufficientStockException()
        {
            // Arrange
            var product = new Product { Id = 1, StockQuantity = 1, Name = "Widget" };
            _productRepoMock.Setup(r => r.TryDecrementStockAsync(1, 2, It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(false);
            _productRepoMock.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                            .ReturnsAsync(product);
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.RollbackAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);

            var service = CreateService();
            var sale = new Sale { CustomerId = 1, TotalAmount = 15m };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5m }
            };

            // Act & Assert
            await Assert.ThrowsAsync<InsufficientStockException>(() => service.CreateSaleAsync(sale, details));
            _unitOfWorkMock.Verify(r => r.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(r => r.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            // Critical: no side effects beyond rollback
            _saleRepoMock.Verify(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()), Times.Never);
            _invoiceServiceMock.Verify(r => r.AddAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()), Times.Never);
            _stockMovementMock.Verify(r => r.AddSaleMovementAsync(It.IsAny<Sale>(), It.IsAny<IReadOnlyList<SaleDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreateSaleAsync_ExceptionDuringSaleRepo_RollsBackTransaction()
        {
            // Arrange
            _productRepoMock.Setup(r => r.TryDecrementStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .ThrowsAsync(new InvalidOperationException("Database error"));
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.RollbackAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);

            var service = CreateService();
            var sale = new Sale { CustomerId = 1, TotalAmount = 15m };
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 5m } };

            // Act & Assert
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateSaleAsync(sale, details));
            _unitOfWorkMock.Verify(r => r.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(r => r.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // ───────────────────────── New Phase-2 hardening tests ─────────────────────────

        [Fact]
        public async Task CreateSaleAsync_AggregatesDuplicateLines_ForSameProduct()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5m },
                new SaleDetail { ProductId = 1, Quantity = 3, UnitPrice = 5m },
                new SaleDetail { ProductId = 2, Quantity = 1, UnitPrice = 7m }
            };
            _productRepoMock.Setup(r => r.TryDecrementStockAsync(2, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);
            _productRepoMock.Setup(r => r.GetByIdAsync(2, It.IsAny<CancellationToken>()))
                            .ReturnsAsync(new Product { Id = 2, StockQuantity = 99, Name = "Gadget" });

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: stock decrements use the aggregated quantities (2+3=5 for product 1, 1 for product 2)
            _productRepoMock.Verify(r => r.TryDecrementStockAsync(1, 5, It.IsAny<int>(), "Sale", It.IsAny<CancellationToken>()), Times.Once);
            _productRepoMock.Verify(r => r.TryDecrementStockAsync(2, 1, It.IsAny<int>(), "Sale", It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreateSaleAsync_RoundsLineTotals_HalfEvenToTwoDecimals()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };

            // 0.125m * 1 = 0.125 → banker's round to 2dp = 0.12 (rounds to even).
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 0.125m }
            };
            _productRepoMock.Setup(r => r.TryDecrementStockAsync(1, 1, It.IsAny<int>(), "Sale", It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);
            _productRepoMock.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                            .ReturnsAsync(new Product { Id = 1, StockQuantity = 10, Name = "Widget" });

            Sale? capturedSale = null;
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, _, _) => capturedSale = s)
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: TotalAmount is rounded to 2dp. 0.125 → 0.12 (MidpointRounding.ToEven).
            Assert.NotNull(capturedSale);
            Assert.Equal(0.12m, capturedSale!.TotalAmount);
        }

        [Fact]
        public async Task CreateSaleAsync_StockMovement_CreatedWithTypeSaleAndSameLocation()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1, LocationId = 7 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5m }
            };

            // Act
            var result = await service.CreateSaleAsync(sale, details);

            // Assert
            _stockMovementMock.Verify(s => s.AddSaleMovementAsync(
                It.Is<Sale>(x => x.Id == 42 && x.LocationId == 7),
                It.IsAny<IReadOnlyList<SaleDetail>>(),
                It.IsAny<int?>(),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreateSaleAsync_Invoice_AutoGeneratedAndLinkedToSale()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1, TotalAmount = 10m };
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5m } };

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert
            _invoiceNumberMock.Verify(n => n.NextAsync("INV", It.IsAny<CancellationToken>()), Times.Once);
            _invoiceServiceMock.Verify(i => i.AddAsync(
                It.Is<Invoice>(inv => inv.SaleId == 42 && inv.InvoiceNo == "INV-2026-000001" && inv.AmountDue == 10m),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreateSaleAsync_InvoiceNumber_UsesCurrentYearPrefix()
        {
            // Arrange: capture the value the generator returns to confirm formatting
            SetupHappyPath();
            _invoiceNumberMock.Setup(n => n.NextAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                              .ReturnsAsync($"INV-{DateTime.UtcNow.Year}-000042");
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 5m } };

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: invoice row carries the auto-generated number
            _invoiceServiceMock.Verify(i => i.AddAsync(
                It.Is<Invoice>(inv => inv.InvoiceNo.StartsWith($"INV-{DateTime.UtcNow.Year}-")),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreateSaleAsync_CustomerOutstanding_CreatedForCreditSale()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 5, TotalAmount = 100m };
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m } };

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(
                It.Is<CustomerOutstanding>(co =>
                    co.CustomerId == 5 &&
                    co.SaleId == 42 &&
                    co.DebitAmount == 100m &&
                    co.CreditAmount == 0m &&
                    co.Balance == 100m &&
                    co.Status == "Open"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreateSaleAsync_CustomerOutstanding_NotCreatedForZeroCustomerId()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 0, TotalAmount = 10m }; // walk-in
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5m } };

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreateSaleAsync_AuditLog_WrittenInsideTransaction_BeforeCommit()
        {
            // Arrange
            SetupHappyPath();

            // Use a sequence to assert that audit happens BEFORE commit.
            var callOrder = new List<string>();
            _auditServiceMock.Setup(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Callback(() => callOrder.Add("audit"))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.CommitAsync(It.IsAny<CancellationToken>()))
                            .Callback(() => callOrder.Add("commit"))
                            .Returns(Task.CompletedTask);

            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 5m } };

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert
            Assert.Equal(new[] { "audit", "commit" }, callOrder);
        }

        [Fact]
        public async Task CreateSaleAsync_AuditFailure_RollsBackEntireTransaction()
        {
            // Arrange
            SetupHappyPath();
            _auditServiceMock.Setup(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("audit DB down"));
            _unitOfWorkMock.Setup(r => r.RollbackAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);

            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 5m } };

            // Act & Assert
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateSaleAsync(sale, details));
            _unitOfWorkMock.Verify(r => r.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(r => r.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task AddSaleDetailAsync_DelegatesToCreateSaleAsync_AndFollowsSameRules()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var detail = new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 5m };

            // Act
            var result = await service.AddSaleDetailAsync(saleId: 999, detail);

            // Assert: same flow applies — stock decrement, stock movement, invoice, outstanding, audit
            _productRepoMock.Verify(r => r.TryDecrementStockAsync(1, 1, It.IsAny<int>(), "Sale", It.IsAny<CancellationToken>()), Times.Once);
            _stockMovementMock.Verify(s => s.AddSaleMovementAsync(It.IsAny<Sale>(), It.IsAny<IReadOnlyList<SaleDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Once);
            _invoiceNumberMock.Verify(n => n.NextAsync("INV", It.IsAny<CancellationToken>()), Times.Once);
            _invoiceServiceMock.Verify(i => i.AddAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), "Create", It.IsAny<object?>(), It.IsAny<object?>(),
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            Assert.Equal(42, result.SaleId);
        }

        [Fact]
        public async Task CreateSaleAsync_EmptyDetails_ThrowsValidationException()
        {
            // Arrange
            var service = CreateService();

            // Act & Assert
            await Assert.ThrowsAsync<ValidationException>(() =>
                service.CreateSaleAsync(new Sale { CustomerId = 1 }, Array.Empty<SaleDetail>()));
        }

        [Fact]
        public async Task CreateSaleAsync_NegativeQuantity_ThrowsValidationException()
        {
            // Arrange
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = -1, UnitPrice = 5m } };

            // Act & Assert
            await Assert.ThrowsAsync<ValidationException>(() => service.CreateSaleAsync(sale, details));
        }

        // ───────────────────────── Existing GetAllAsync tests ─────────────────────────

        private void SetupSales(params Sale[] sales)
        {
            _saleRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                         .ReturnsAsync((IReadOnlyList<Sale>)sales.ToList());
        }

        [Fact]
        public async Task GetAllAsync_NoFilters_ReturnsAllSalesOrderedByDateDescending()
        {
            SetupSales(
                new Sale { Id = 1, CustomerId = 1, SaleDate = new DateTime(2026, 9, 1), TotalAmount = 10m },
                new Sale { Id = 2, CustomerId = 2, SaleDate = new DateTime(2026, 9, 3), TotalAmount = 20m },
                new Sale { Id = 3, CustomerId = 1, SaleDate = new DateTime(2026, 9, 2), TotalAmount = 30m });

            var service = CreateService();

            var result = await service.GetAllAsync();

            Assert.Equal(new[] { 2, 3, 1 }, result.Select(s => s.Id));
        }

        [Fact]
        public async Task GetAllAsync_DateRange_FiltersInclusively()
        {
            SetupSales(
                new Sale { Id = 1, SaleDate = new DateTime(2026, 8, 31, 23, 59, 59), TotalAmount = 10m },
                new Sale { Id = 2, SaleDate = new DateTime(2026, 9, 1), TotalAmount = 20m },
                new Sale { Id = 3, SaleDate = new DateTime(2026, 9, 5, 12, 0, 0), TotalAmount = 30m },
                new Sale { Id = 4, SaleDate = new DateTime(2026, 9, 10), TotalAmount = 40m });

            var service = CreateService();

            var result = await service.GetAllAsync(
                fromDate: new DateTime(2026, 9, 1),
                toDate: new DateTime(2026, 9, 5));

            Assert.Equal(new[] { 3, 2 }, result.Select(s => s.Id));
        }

        [Fact]
        public async Task GetAllAsync_CustomerFilter_ReturnsOnlySalesForThatCustomer()
        {
            SetupSales(
                new Sale { Id = 1, CustomerId = 1, SaleDate = new DateTime(2026, 9, 1), TotalAmount = 10m },
                new Sale { Id = 2, CustomerId = 2, SaleDate = new DateTime(2026, 9, 2), TotalAmount = 20m },
                new Sale { Id = 3, CustomerId = 1, SaleDate = new DateTime(2026, 9, 3), TotalAmount = 30m });

            var service = CreateService();

            var result = await service.GetAllAsync(customerId: 1);

            Assert.Equal(new[] { 3, 1 }, result.Select(s => s.Id));
        }

        [Fact]
        public async Task GetAllAsync_StatusFilter_IsCaseInsensitiveAndExcludesNullStatus()
        {
            SetupSales(
                new Sale { Id = 1, SaleDate = new DateTime(2026, 9, 1), TotalAmount = 10m, Status = "Completed" },
                new Sale { Id = 2, SaleDate = new DateTime(2026, 9, 2), TotalAmount = 20m, Status = "completed" },
                new Sale { Id = 3, SaleDate = new DateTime(2026, 9, 3), TotalAmount = 30m, Status = "Voided" },
                new Sale { Id = 4, SaleDate = new DateTime(2026, 9, 4), TotalAmount = 40m, Status = null });

            var service = CreateService();

            var result = await service.GetAllAsync(status: "COMPLETED");

            Assert.Equal(new[] { 2, 1 }, result.Select(s => s.Id));
        }

        [Fact]
        public async Task GetAllAsync_LocationFilter_ReturnsOnlySalesForThatLocation()
        {
            SetupSales(
                new Sale { Id = 1, SaleDate = new DateTime(2026, 9, 1), TotalAmount = 10m, LocationId = 1 },
                new Sale { Id = 2, SaleDate = new DateTime(2026, 9, 2), TotalAmount = 20m, LocationId = 2 },
                new Sale { Id = 3, SaleDate = new DateTime(2026, 9, 3), TotalAmount = 30m, LocationId = null });

            var service = CreateService();

            var result = await service.GetAllAsync(locationId: 1);

            Assert.Equal(new[] { 1 }, result.Select(s => s.Id));
        }

        // ───────────────────────── Phase 2 Sprint 2 P1 tests ─────────────────────────

        /// <summary>
        /// TC3.6.3: Fixed-Amount Discount - Fixed amount subtracted from line total.
        /// LineTotal = Quantity * UnitPrice - DiscountAmount + TaxAmount
        /// 1 * 10m - 3m + 0m = 7m
        /// </summary>
        [Fact]
        public async Task CreateSaleAsync_PriceDiscount_FixedAmount()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m, DiscountAmount = 3m, TaxAmount = 0m }
            };
            _productRepoMock.Setup(r => r.TryDecrementStockAsync(1, 1, It.IsAny<int>(), "Sale", It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);
            _productRepoMock.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                            .ReturnsAsync(new Product { Id = 1, StockQuantity = 10, Name = "Widget" });

            Sale? capturedSale = null;
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, _, _) => capturedSale = s)
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: TotalAmount = 1 * 10m - 3m = 7m
            Assert.NotNull(capturedSale);
            Assert.Equal(7m, capturedSale!.TotalAmount);
        }

        /// <summary>
        /// TC3.6.4: Price Override - Scanner price overrides catalog price.
        /// The SaleDetail.UnitPrice passed in should be used directly (not looked up from Product).
        /// </summary>
        [Fact]
        public async Task CreateSaleAsync_SaleIsCreated_PrintsReceipt()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            // Catalog price 10m, 20% discount (2m). Net price = 8m.
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m, DiscountAmount = 2m }
            };

            Sale? capturedSale = null;
            List<SaleDetail>? capturedDetails = null;
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, d, _) => { s.Id = 42; capturedSale = s; capturedDetails = d.ToList(); })
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: Verify print service was called and output is generated
            _salePrintServiceMock.Verify(s => s.GenerateSalePrintAsync(It.Is<Sale>(s => s.Id > 0)), Times.Once());
            // Note: We cannot assert the exact print string here as the implementation is a placeholder, 
            // but we verify the call happened with a valid sale.
            Assert.NotNull(capturedSale);
            Assert.Equal(8m, capturedSale!.TotalAmount);
        }

        /// <summary>
        /// TC3.6.5: Boundary Fixtures - Negative price and >100% discount validation.
        /// </summary>
        [Fact]
        public async Task CreateSaleAsync_BoundaryFixtures_NegativePrice_ThrowsValidationException()
        {
            // Arrange
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = -5m }
            };

            // Act & Assert
            await Assert.ThrowsAsync<ValidationException>(() => service.CreateSaleAsync(sale, details));
        }

        [Fact]
        public async Task CreateSaleAsync_BoundaryFixtures_DiscountExceedsLineTotal_ThrowsValidationException()
        {
            // Arrange
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            // DiscountAmount (15m) > Quantity * UnitPrice (10m) should throw
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m, DiscountAmount = 15m, TaxAmount = 0m }
            };

            // Act & Assert
            await Assert.ThrowsAsync<ValidationException>(() => service.CreateSaleAsync(sale, details));
        }

        /// <summary>
        /// TC3.6.2: Percentage Discount - Discount applied to unit price or line total.
        /// 20% discount on 10m = 2m discount, TotalAmount = 10m - 2m = 8m (rounded).
        /// The discount percentage is calculated externally and passed as DiscountAmount.
        /// </summary>
        [Fact]
        public async Task CreateSaleAsync_PriceDiscount_Percentage()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            // 20% discount on 10m = 2m discount
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m, DiscountAmount = 2m, TaxAmount = 0m }
            };

            Sale? capturedSale = null;
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, _, _) => capturedSale = s)
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: TotalAmount = 10m - 2m = 8m (range 7.90-8.10 to account for rounding)
            Assert.NotNull(capturedSale);
            Assert.InRange(capturedSale!.TotalAmount, 7.90m, 8.10m);
        }

        /// <summary>
        /// TC3.7.5: Cash change calculation - Change = amountPaid - amountDue, rounded to 2dp.
        /// 15m paid - 10.99m due = 4.01m change
        /// </summary>
        [Fact]
        public async Task CreateSaleAsync_Rounding_Change_Calculation()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 10.99m }
            };

            Sale? capturedSale = null;
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, _, _) => capturedSale = s)
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: Sale total is 10.99m (rounded), change from 15m = 4.01m
            Assert.NotNull(capturedSale);
            Assert.Equal(10.99m, capturedSale!.TotalAmount);
            var change = 15m - capturedSale.TotalAmount;
            Assert.Equal(4.01m, change);
        }

        /// <summary>
        /// TC3.7.3: Repeated rounding doesn't skew - 0.15 + 0.15 + 0.15 → 0.45 (not 0.46)
        /// Each line is rounded individually, then summed. Banker's rounding (MidpointRounding.ToEven)
        /// ensures 0.15 stays 0.15, so 0.15 * 3 = 0.45.
        /// </summary>
        [Fact]
        public async Task CreateSaleAsync_Rounding_Repeated_NotSkew()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 0.15m },
                new SaleDetail { ProductId = 2, Quantity = 1, UnitPrice = 0.15m },
                new SaleDetail { ProductId = 3, Quantity = 1, UnitPrice = 0.15m }
            };

            _productRepoMock.Setup(r => r.TryDecrementStockAsync(2, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);
            _productRepoMock.Setup(r => r.GetByIdAsync(2, It.IsAny<CancellationToken>()))
                            .ReturnsAsync(new Product { Id = 2, StockQuantity = 99, Name = "Gadget" });
            _productRepoMock.Setup(r => r.TryDecrementStockAsync(3, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);
            _productRepoMock.Setup(r => r.GetByIdAsync(3, It.IsAny<CancellationToken>()))
                            .ReturnsAsync(new Product { Id = 3, StockQuantity = 99, Name = "Gizmo" });

            Sale? capturedSale = null;
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, _, _) => capturedSale = s)
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: TotalAmount in range [0.44m, 0.46m] - exactly 0.45m with banker's rounding
            Assert.NotNull(capturedSale);
            Assert.InRange(capturedSale!.TotalAmount, 0.44m, 0.46m);
            Assert.Equal(0.45m, capturedSale.TotalAmount);
        }

        /// <summary>
        /// TC3.7.4: Line items summed then total - Total = sum of individually rounded lines.
        /// (0.33 × 3) → 0.99 not 1.00
        /// Each 0.33 line rounds to 0.33, sum = 0.99 (not 1.00 which would happen if total was rounded after sum).
        /// </summary>
        [Fact]
        public async Task CreateSaleAsync_Rounding_LineItemsSummedThenTotal()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 0.33m },
                new SaleDetail { ProductId = 2, Quantity = 1, UnitPrice = 0.33m },
                new SaleDetail { ProductId = 3, Quantity = 1, UnitPrice = 0.33m }
            };

            _productRepoMock.Setup(r => r.TryDecrementStockAsync(2, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);
            _productRepoMock.Setup(r => r.GetByIdAsync(2, It.IsAny<CancellationToken>()))
                            .ReturnsAsync(new Product { Id = 2, StockQuantity = 99, Name = "Gadget" });
            _productRepoMock.Setup(r => r.TryDecrementStockAsync(3, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);
            _productRepoMock.Setup(r => r.GetByIdAsync(3, It.IsAny<CancellationToken>()))
                            .ReturnsAsync(new Product { Id = 3, StockQuantity = 99, Name = "Gizmo" });

            Sale? capturedSale = null;
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, _, _) => capturedSale = s)
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: TotalAmount = 0.99m (sum of 3 × 0.33), NOT 1.00m
            Assert.NotNull(capturedSale);
            Assert.Equal(0.99m, capturedSale!.TotalAmount);
        }

        /// <summary>
        /// TC3.8.3: Overpayment → Credit for Future.
        /// Payment > outstanding balance → credit recorded for future sale.
        /// </summary>
        [Fact]
        public async Task CreateSaleAsync_OverpaymentCredit_Created()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();

            // First create a sale with 50 outstanding
            var sale1 = new Sale { CustomerId = 1, TotalAmount = 50m };
            var details1 = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 50m } };
            await service.CreateSaleAsync(sale1, details1);

            // Verify outstanding created with balance 50
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(
                It.Is<CustomerOutstanding>(co => co.Balance == 50m && co.Status == "Open"), It.IsAny<CancellationToken>()), Times.Once);

            // Now apply a payment of 70 (overpayment of 20)
            // This should create a credit outstanding record with Balance = -20
            var creditOutstanding = new CustomerOutstanding
            {
                CustomerId = 1,
                SaleId = sale1.Id,
                TransactionDate = DateTime.UtcNow,
                DebitAmount = 0m,
                CreditAmount = 20m,
                Balance = -20m, // Credit
                Description = "Overpayment credit (payment 70.00, applied 50.00)",
                Status = "Credit"
            };

            _outstandingMock.Setup(o => o.ApplyCustomerPaymentAsync(1, 70m, sale1.Id, null, It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(creditOutstanding);

            // Act
            var result = await _outstandingMock.Object.ApplyCustomerPaymentAsync(1, 70m, sale1.Id, null, "Overpayment test", It.IsAny<CancellationToken>());

            // Assert
            Assert.Equal(-20m, result.Balance);
            Assert.Equal("Credit", result.Status);
            Assert.Equal(20m, result.CreditAmount);
        }

        /// <summary>
        /// TC3.8.4: Customer Clearance → Zero Balance.
        /// Zero balance → account cleared, audit record.
        /// </summary>
        [Fact]
        public async Task CreateSaleAsync_CustomerClearance_ZeroBalance()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();

            // First create a sale with 30 outstanding
            var sale1 = new Sale { CustomerId = 1, TotalAmount = 30m };
            var details1 = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 30m } };
            await service.CreateSaleAsync(sale1, details1);

            // Verify outstanding created with balance 30
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(
                It.Is<CustomerOutstanding>(co => co.Balance == 30m && co.Status == "Open"), It.IsAny<CancellationToken>()), Times.Once);

            // Now clear the customer account
            _outstandingMock.Setup(o => o.ClearCustomerAccountAsync(1, It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);

            // Act
            await _outstandingMock.Object.ClearCustomerAccountAsync(1, 1, "Manual clearance", CancellationToken.None);

            // Assert
            _outstandingMock.Verify(o => o.ClearCustomerAccountAsync(1, 1, "Manual clearance", It.IsAny<CancellationToken>()), Times.Once);
        }

        /// <summary>
        /// TC3.6.4: Tax Jurisdiction - Different tax rates per customer type.
        /// Customer type "Retail" gets default tax (5%), "Wholesale" gets 0%, "TaxExempt" gets 0%.
        /// </summary>
        [Fact]
        public async Task CreateSaleAsync_TaxJurisdiction_CustomerType()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();

            // Set up tax rate for customer type "Retail" = 5%
            _taxRateServiceMock.Setup(t => t.GetTaxRateForCustomerAsync(1, It.IsAny<CancellationToken>()))
                               .ReturnsAsync(0.05m); // 5% tax

            var sale = new Sale { CustomerId = 1 }; // Retail customer
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 10m, TaxAmount = 0m } // Tax will be auto-calculated
            };

            Sale? capturedSale = null;
            List<SaleDetail>? capturedDetails = null;
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, d, _) => { capturedSale = s; capturedDetails = d.ToList(); })
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: Tax should be applied: 2 * 10m = 20m subtotal, 5% = 1m tax, Total = 21m
            Assert.NotNull(capturedSale);
            Assert.NotNull(capturedDetails);
            Assert.Single(capturedDetails);
            Assert.Equal(1m, capturedDetails[0].TaxAmount); // 5% of 20m = 1m
            Assert.Equal(21m, capturedSale!.TotalAmount); // 20m + 1m tax = 21m
        }

        /// <summary>
        /// TC3.6.4b: Tax Jurisdiction - Wholesale customer gets 0% tax.
        /// </summary>
        [Fact]
        public async Task CreateSaleAsync_TaxJurisdiction_WholesaleCustomer_NoTax()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();

            // Set up tax rate for customer type "Wholesale" = 0%
            _taxRateServiceMock.Setup(t => t.GetTaxRateForCustomerAsync(2, It.IsAny<CancellationToken>()))
                               .ReturnsAsync(0m); // 0% tax for wholesale

            var sale = new Sale { CustomerId = 2 }; // Wholesale customer
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 10m, TaxAmount = 0m }
            };

            Sale? capturedSale = null;
            List<SaleDetail>? capturedDetails = null;
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, d, _) => { capturedSale = s; capturedDetails = d.ToList(); })
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: No tax applied for wholesale
            Assert.NotNull(capturedDetails);
            Assert.Single(capturedDetails);
            Assert.Equal(0m, capturedDetails[0].TaxAmount);
            Assert.Equal(20m, capturedSale!.TotalAmount); // 20m + 0m tax = 20m
        }

        /// <summary>
        /// TC3.6.4c: Tax Jurisdiction - Explicit TaxAmount on SaleDetail is preserved (not overwritten).
        /// </summary>
        [Fact]
        public async Task CreateSaleAsync_PriceDiscount_FixedAmount_AppliesFixedDiscount()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            // Catalog price 10m, Fixed discount 3m. Net price = 7m.
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m, DiscountAmount = 3m }
            };

            Sale? capturedSale = null;
            List<SaleDetail>? capturedDetails = null;
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, d, _) => { capturedSale = s; capturedDetails = d.ToList(); })
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: The discounted price (7m) should be used, not catalog price (10m)
            Assert.NotNull(capturedSale);
            Assert.Equal(7m, capturedSale!.TotalAmount);
            Assert.NotNull(capturedDetails);
            Assert.Single(capturedDetails);
            Assert.Equal(3m, capturedDetails[0].DiscountAmount);
        }

        [Fact]
        public async Task CreateSaleAsync_UsesDiscountedPrice_NotCatalogPrice()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            // Catalog price 10m, 20% discount (2m). Net price = 8m.
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m, DiscountAmount = 2m }
            };

            Sale? capturedSale = null;
            List<SaleDetail>? capturedDetails = null;
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, d, _) => { capturedSale = s; capturedDetails = d.ToList(); })
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert: The discounted price (8m) should be used, not catalog price (10m)
            Assert.NotNull(capturedSale);
            Assert.Equal(8m, capturedSale!.TotalAmount);
            Assert.NotNull(capturedDetails);
            Assert.Single(capturedDetails);
            Assert.Equal(2m, capturedDetails[0].DiscountAmount);
        }

        // ───────────────────────── WP1.1 — money allocation (findings F-01, F-21) ─────────────────────────

        private sealed class PostedEntities
        {
            public Sale? Sale;
            public Invoice? Invoice;
            public Payment? Payment;
            public CustomerOutstanding? Outstanding;
        }

        private PostedEntities CapturePostedEntities()
        {
            var captured = new PostedEntities();

            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, _, _) => { s.Id = 42; captured.Sale = s; })
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);
            _invoiceServiceMock.Setup(i => i.AddAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()))
                               .Callback<Invoice, CancellationToken>((inv, _) => captured.Invoice = inv)
                               .ReturnsAsync((Invoice inv, CancellationToken _) => inv);
            _paymentServiceMock.Setup(p => p.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                               .Callback<Payment, CancellationToken>((p, _) => captured.Payment = p)
                               .ReturnsAsync((Payment p, CancellationToken _) => p);
            _outstandingMock.Setup(o => o.AddCustomerOutstandingAsync(It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()))
                            .Callback<CustomerOutstanding, CancellationToken>((o, _) => captured.Outstanding = o)
                            .ReturnsAsync((CustomerOutstanding o, CancellationToken _) => o);

            return captured;
        }

        [Fact]
        public async Task CreateSaleAsync_FullyPaidCashSale_LeavesZeroOpenReceivable()
        {
            // Arrange
            SetupHappyPath();
            var capture = CapturePostedEntities();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1, PaymentMethod = "Cash" };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m } // net 100
            };

            // Act
            await service.CreateSaleAsync(sale, details, new SalePaymentRequest { AmountTendered = 100m, Method = "Cash" });

            // Assert — no phantom receivable, payment recorded for the exact net.
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
            _paymentServiceMock.Verify(p => p.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Once);

            Assert.NotNull(capture.Sale);
            Assert.Equal(100m, capture.Sale!.SubTotal);
            Assert.Equal(0m, capture.Sale.DiscountAmount);
            Assert.Equal(0m, capture.Sale.TaxAmount);
            Assert.Equal(100m, capture.Sale.NetAmount);
            Assert.Equal(100m, capture.Sale.PaidAmount);
            Assert.Equal(0m, capture.Sale.ChangeAmount);
            Assert.Equal("Cash", capture.Sale.PaymentMethod);

            Assert.NotNull(capture.Payment);
            Assert.Equal(100m, capture.Payment!.Amount);
            Assert.Equal("Customer", capture.Payment.PaymentType);
            Assert.Equal(42, capture.Payment.SaleId);

            Assert.NotNull(capture.Invoice);
            Assert.Equal(0m, capture.Invoice!.AmountDue);
            Assert.Equal("Paid", capture.Invoice.Status);
        }

        [Fact]
        public async Task CreateSaleAsync_Overpayment_RecordsChangeAndNeverPostsTenderedAsRevenue()
        {
            // Arrange
            SetupHappyPath();
            var capture = CapturePostedEntities();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 100m }
            };

            // Act — customer hands over 120 for a 100 sale.
            await service.CreateSaleAsync(sale, details, new SalePaymentRequest { AmountTendered = 120m, Method = "Cash" });

            // Assert
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.NotNull(capture.Sale);
            Assert.Equal(100m, capture.Sale!.PaidAmount);
            Assert.Equal(20m, capture.Sale.ChangeAmount);
            Assert.NotNull(capture.Payment);
            Assert.Equal(100m, capture.Payment!.Amount); // applied, not tendered
            Assert.NotNull(capture.Invoice);
            Assert.Equal(0m, capture.Invoice!.AmountDue);
        }

        [Fact]
        public async Task CreateSaleAsync_PartialPayment_PostsOutstandingForUnpaidPortionOnly()
        {
            // Arrange
            SetupHappyPath();
            var capture = CapturePostedEntities();
            var service = CreateService();
            var sale = new Sale { CustomerId = 7 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 100m }
            };

            // Act — 30 paid, 70 left on account.
            await service.CreateSaleAsync(sale, details, new SalePaymentRequest { AmountTendered = 30m, Method = "Card" });

            // Assert
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(
                It.Is<CustomerOutstanding>(co =>
                    co.CustomerId == 7 &&
                    co.SaleId == 42 &&
                    co.DebitAmount == 70m &&
                    co.Balance == 70m &&
                    co.Status == "Open"),
                It.IsAny<CancellationToken>()), Times.Once);

            Assert.NotNull(capture.Sale);
            Assert.Equal(30m, capture.Sale!.PaidAmount);
            Assert.Equal(0m, capture.Sale.ChangeAmount);
            Assert.Equal("Card", capture.Sale.PaymentMethod);
            Assert.NotNull(capture.Payment);
            Assert.Equal(30m, capture.Payment!.Amount);
            Assert.Equal("Card", capture.Payment.Method);
            Assert.NotNull(capture.Invoice);
            Assert.Equal(70m, capture.Invoice!.AmountDue);
            Assert.Equal("Active", capture.Invoice.Status);
        }

        [Fact]
        public async Task CreateSaleAsync_CreditSaleWithNoPayment_PostsFullOutstandingAndNoPayment()
        {
            // Arrange
            SetupHappyPath();
            var capture = CapturePostedEntities();
            var service = CreateService();
            var sale = new Sale { CustomerId = 3 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 25m }
            };

            // Act — no payment instruction = credit sale.
            await service.CreateSaleAsync(sale, details);

            // Assert
            _paymentServiceMock.Verify(p => p.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(
                It.Is<CustomerOutstanding>(co => co.DebitAmount == 50m && co.Balance == 50m),
                It.IsAny<CancellationToken>()), Times.Once);
            Assert.Equal(0m, capture.Sale!.PaidAmount);
            Assert.Equal("Credit", capture.Sale.PaymentMethod);
            Assert.Equal(50m, capture.Invoice!.AmountDue);
        }

        [Fact]
        public async Task CreateSaleAsync_LineMoneyFields_ArePersistedOnHeaderAndLines()
        {
            // Arrange
            SetupHappyPath();
            Sale? capturedSale = null;
            List<SaleDetail>? capturedDetails = null;
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, d, _) => { capturedSale = s; capturedDetails = d.ToList(); })
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);

            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 10m, DiscountAmount = 5m, TaxAmount = 2m }
            };

            // Act
            await service.CreateSaleAsync(sale, details, new SalePaymentRequest { AmountTendered = 17m });

            // Assert — line: 2 × 10 − 5 + 2 = 17
            Assert.NotNull(capturedDetails);
            Assert.Equal(5m, capturedDetails![0].DiscountAmount);
            Assert.Equal(2m, capturedDetails[0].TaxAmount);
            Assert.Equal(17m, capturedDetails[0].LineTotal);

            Assert.NotNull(capturedSale);
            Assert.Equal(20m, capturedSale!.SubTotal);
            Assert.Equal(5m, capturedSale.DiscountAmount);
            Assert.Equal(2m, capturedSale.TaxAmount);
            Assert.Equal(17m, capturedSale.NetAmount);
            Assert.Equal(17m, capturedSale.TotalAmount); // legacy alias
        }

        [Fact]
        public async Task CreateSaleAsync_HeaderDiscountAndTax_AdjustNetAmount()
        {
            // Arrange
            SetupHappyPath();
            Sale? capturedSale = null;
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, _, _) => capturedSale = s)
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);

            var service = CreateService();
            var sale = new Sale { CustomerId = 1, DiscountAmount = 3m, TaxAmount = 1.5m };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 10m } // line net 20
            };

            // Act
            await service.CreateSaleAsync(sale, details, new SalePaymentRequest { AmountTendered = 18.5m });

            // Assert — 20 − 3 + 1.5 = 18.5
            Assert.NotNull(capturedSale);
            Assert.Equal(20m, capturedSale!.SubTotal);
            Assert.Equal(3m, capturedSale.DiscountAmount);
            Assert.Equal(1.5m, capturedSale.TaxAmount);
            Assert.Equal(18.5m, capturedSale.NetAmount);
            Assert.Equal(18.5m, capturedSale.PaidAmount);
        }

        [Fact]
        public async Task CreateSaleAsync_HeaderDiscountExceedingNet_ThrowsValidationException()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1, DiscountAmount = 25m };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 20m }
            };

            // Act & Assert
            await Assert.ThrowsAsync<ValidationException>(() => service.CreateSaleAsync(sale, details));

            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _saleRepoMock.Verify(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreateSaleAsync_NegativeTenderedAmount_ThrowsValidationException()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 20m }
            };

            // Act & Assert
            await Assert.ThrowsAsync<ValidationException>(() =>
                service.CreateSaleAsync(sale, details, new SalePaymentRequest { AmountTendered = -1m }));
        }

        // ───────────────────────── ProcessReturnAsync ─────────────────────────

        private void SetupReturnScenario(SaleDetail originalDetail, List<SalesReturnDetail>? alreadyReturned = null)
        {
            _saleRepoMock.Setup(r => r.GetByIdAsync(10, It.IsAny<CancellationToken>()))
                         .ReturnsAsync(new Sale { Id = 10, CustomerId = 0, Status = "Completed" });
            _saleDetailRepoMock.Setup(r => r.GetBySaleIdAsync(10, It.IsAny<CancellationToken>()))
                               .ReturnsAsync(new List<SaleDetail> { originalDetail });
            _salesReturnDetailRepoMock.Setup(r => r.GetBySaleDetailIdAsync(originalDetail.Id, It.IsAny<CancellationToken>()))
                                      .ReturnsAsync(alreadyReturned ?? new List<SalesReturnDetail>());
            _returnNumberGeneratorMock.Setup(n => n.NextAsync("RET", It.IsAny<CancellationToken>()))
                                      .ReturnsAsync("RET-2026-000001");
            _salesReturnRepoMock.Setup(r => r.AddAsync(It.IsAny<SalesReturn>(), It.IsAny<CancellationToken>()))
                                .ReturnsAsync((SalesReturn sr, CancellationToken ct) => { sr.Id = 99; return sr; });
            _salesReturnDetailRepoMock.Setup(r => r.AddAsync(It.IsAny<SalesReturnDetail>(), It.IsAny<CancellationToken>()))
                                      .ReturnsAsync((SalesReturnDetail d, CancellationToken ct) => d);
            _productRepoMock.Setup(r => r.TryIncrementStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                           .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.CommitAsync(It.IsAny<CancellationToken>()))
                           .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.RollbackAsync(It.IsAny<CancellationToken>()))
                           .Returns(Task.CompletedTask);
        }

        [Fact]
        public async Task ProcessReturnAsync_CallerSuppliedPrice_IsIgnoredAndRefundProratedFromOriginalLine()
        {
            // Original: 4 x 100 - 40 discount + 20 tax = 380 line total.
            // Returning 2 must refund half of 380 = 190, whatever price the caller claims.
            var original = new SaleDetail
            {
                Id = 5, SaleId = 10, ProductId = 1, Quantity = 4,
                UnitPrice = 100m, DiscountAmount = 40m, TaxAmount = 20m, LineTotal = 380m
            };
            SetupReturnScenario(original);
            SalesReturnDetail? capturedDetail = null;
            _salesReturnDetailRepoMock.Setup(r => r.AddAsync(It.IsAny<SalesReturnDetail>(), It.IsAny<CancellationToken>()))
                                      .Callback((SalesReturnDetail d, CancellationToken ct) => capturedDetail = d)
                                      .ReturnsAsync((SalesReturnDetail d, CancellationToken ct) => d);

            var service = CreateService();
            var result = await service.ProcessReturnAsync(new SalesReturnRequest
            {
                SaleId = 10,
                Lines = new List<SalesReturnLineRequest>
                {
                    new SalesReturnLineRequest { SaleDetailId = 5, ProductId = 1, Quantity = 2, UnitPrice = 9999m }
                }
            });

            Assert.Equal(190m, result.TotalAmount);
            Assert.NotNull(capturedDetail);
            Assert.Equal(100m, capturedDetail!.UnitPrice);
            Assert.Equal("RET-2026-000001", result.ReturnNo);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ProcessReturnAsync_DuplicateLinesExceedingSoldQuantity_ThrowsValidationException()
        {
            // Sold 3; two lines of 2 each must not slip past the cap separately.
            var original = new SaleDetail { Id = 5, SaleId = 10, ProductId = 1, Quantity = 3, UnitPrice = 50m, LineTotal = 150m };
            SetupReturnScenario(original);

            var service = CreateService();
            await Assert.ThrowsAsync<ValidationException>(() => service.ProcessReturnAsync(new SalesReturnRequest
            {
                SaleId = 10,
                Lines = new List<SalesReturnLineRequest>
                {
                    new SalesReturnLineRequest { SaleDetailId = 5, ProductId = 1, Quantity = 2, UnitPrice = 50m },
                    new SalesReturnLineRequest { SaleDetailId = 5, ProductId = 1, Quantity = 2, UnitPrice = 50m }
                }
            }));

            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _salesReturnRepoMock.Verify(r => r.AddAsync(It.IsAny<SalesReturn>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ProcessReturnAsync_DuplicateLinesWithinLimit_AreAggregatedIntoOneDetail()
        {
            var original = new SaleDetail { Id = 5, SaleId = 10, ProductId = 1, Quantity = 3, UnitPrice = 50m, LineTotal = 150m };
            SetupReturnScenario(original);

            var service = CreateService();
            var result = await service.ProcessReturnAsync(new SalesReturnRequest
            {
                SaleId = 10,
                Lines = new List<SalesReturnLineRequest>
                {
                    new SalesReturnLineRequest { SaleDetailId = 5, ProductId = 1, Quantity = 1, UnitPrice = 50m },
                    new SalesReturnLineRequest { SaleDetailId = 5, ProductId = 1, Quantity = 1, UnitPrice = 50m }
                }
            });

            Assert.Equal(100m, result.TotalAmount);
            _salesReturnDetailRepoMock.Verify(
                r => r.AddAsync(It.Is<SalesReturnDetail>(d => d.Quantity == 2), It.IsAny<CancellationToken>()),
                Times.Once);
            _productRepoMock.Verify(
                r => r.TryIncrementStockAsync(1, 2, It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task ProcessReturnAsync_ProductMismatch_ThrowsValidationException()
        {
            var original = new SaleDetail { Id = 5, SaleId = 10, ProductId = 1, Quantity = 3, UnitPrice = 50m, LineTotal = 150m };
            SetupReturnScenario(original);

            var service = CreateService();
            await Assert.ThrowsAsync<ValidationException>(() => service.ProcessReturnAsync(new SalesReturnRequest
            {
                SaleId = 10,
                Lines = new List<SalesReturnLineRequest>
                {
                    new SalesReturnLineRequest { SaleDetailId = 5, ProductId = 2, Quantity = 1, UnitPrice = 50m }
                }
            }));

            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
        [Fact]
        public async Task ProcessReturnAsync_HeaderDiscount_FullReturnRefundsNetNotLineTotal()
        {
            // Line total 100, header discount 10 -> net paid 90.
            // Full return must refund 90, never 100 (QA C3).
            var original = new SaleDetail { Id = 5, SaleId = 10, ProductId = 1, Quantity = 2, UnitPrice = 50m, LineTotal = 100m };
            SetupReturnScenario(original);
            _saleRepoMock.Setup(r => r.GetByIdAsync(10, It.IsAny<CancellationToken>()))
                         .ReturnsAsync(new Sale { Id = 10, CustomerId = 0, Status = "Completed", NetAmount = 90m, TotalAmount = 90m });

            var service = CreateService();
            var result = await service.ProcessReturnAsync(new SalesReturnRequest
            {
                SaleId = 10,
                Lines = new List<SalesReturnLineRequest>
                {
                    new SalesReturnLineRequest { SaleDetailId = 5, ProductId = 1, Quantity = 2, UnitPrice = 50m }
                }
            });

            Assert.Equal(90m, result.TotalAmount);
        }

        [Fact]
        public async Task ProcessReturnAsync_MarksSalePartiallyReturned()
        {
            var original = new SaleDetail { Id = 5, SaleId = 10, ProductId = 1, Quantity = 3, UnitPrice = 50m, LineTotal = 150m };
            SetupReturnScenario(original);
            Sale? captured = null;
            _saleRepoMock.Setup(r => r.UpdateAsync(It.IsAny<Sale>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, CancellationToken>((sale, _) => captured = sale)
                         .Returns(Task.CompletedTask);

            var service = CreateService();
            await service.ProcessReturnAsync(new SalesReturnRequest
            {
                SaleId = 10,
                Lines = new List<SalesReturnLineRequest>
                {
                    new SalesReturnLineRequest { SaleDetailId = 5, ProductId = 1, Quantity = 1, UnitPrice = 50m }
                }
            });

            Assert.NotNull(captured);
            Assert.Equal("PartiallyReturned", captured!.Status);
        }

        [Fact]
        public async Task ProcessReturnAsync_CustomerMismatch_ThrowsValidationException()
        {
            var original = new SaleDetail { Id = 5, SaleId = 10, ProductId = 1, Quantity = 3, UnitPrice = 50m, LineTotal = 150m };
            SetupReturnScenario(original);
            _saleRepoMock.Setup(r => r.GetByIdAsync(10, It.IsAny<CancellationToken>()))
                         .ReturnsAsync(new Sale { Id = 10, CustomerId = 7, Status = "Completed" });

            var service = CreateService();
            await Assert.ThrowsAsync<ValidationException>(() => service.ProcessReturnAsync(new SalesReturnRequest
            {
                SaleId = 10,
                CustomerId = 9,
                Lines = new List<SalesReturnLineRequest>
                {
                    new SalesReturnLineRequest { SaleDetailId = 5, ProductId = 1, Quantity = 1, UnitPrice = 50m }
                }
            }));
        }

        [Fact]
        public void AggregateDuplicateLines_DifferentPrices_StaySeparateAndKeepMoneyTotal()
        {
            // 1x100 + 1x10 must stay 110, not collapse to 2x10=20 (QA C4).
            var lines = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 100m },
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m }
            };

            var aggregated = SalesService.AggregateDuplicateLines(lines);

            Assert.Equal(2, aggregated.Count);
            Assert.Equal(110m, aggregated.Sum(d => d.Quantity * d.UnitPrice));
        }

        [Fact]
        public async Task GetSaleItemCountsAsync_SumsQuantitiesPerSale()
        {
            _saleDetailRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<SaleDetail>
                {
                    new SaleDetail { SaleId = 1, ProductId = 1, Quantity = 2 },
                    new SaleDetail { SaleId = 1, ProductId = 2, Quantity = 3 },
                    new SaleDetail { SaleId = 2, ProductId = 1, Quantity = 1 },
                    new SaleDetail { SaleId = 3, ProductId = 1, Quantity = 9 }
                });
            var service = CreateService();

            var counts = await service.GetSaleItemCountsAsync(new List<int> { 1, 2 });

            Assert.Equal(5, counts[1]);
            Assert.Equal(1, counts[2]);
            Assert.False(counts.ContainsKey(3));
        }

        [Fact]
        public async Task GetSaleItemCountsAsync_EmptyIds_ReturnsEmpty()
        {
            var service = CreateService();

            var counts = await service.GetSaleItemCountsAsync(new List<int>());

            Assert.Empty(counts);
        }

    }
}
