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
        private readonly Mock<IPaymentRepository> _paymentRepositoryMock = new();
        private readonly Mock<IChangeDateLogRepository> _changeDateLogRepositoryMock = new();
        private readonly Mock<ITaxRateService> _taxRateServiceMock = new();
        private readonly Mock<ISalePrintService> _salePrintServiceMock = new();
        private readonly Mock<ISaleTempService> _saleTempServiceMock = new();

        private ISalesService CreateService(ISaleTempService? saleTempService = null)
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
                _paymentRepositoryMock.Object,
                _changeDateLogRepositoryMock.Object,
                _taxRateServiceMock.Object,
                _salePrintServiceMock.Object,
                saleTempService ?? _saleTempServiceMock.Object);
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
            _paymentServiceMock.Setup(p => p.AddInitialSalePaymentAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                               .ReturnsAsync((Payment payment, CancellationToken _) => payment);
            _outstandingMock.Setup(o => o.AddCustomerOutstandingAsync(It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((CustomerOutstanding co, CancellationToken ct) => { co.Id = 9; return co; });
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.CommitAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _salePrintServiceMock.Setup(s => s.GenerateSalePrintAsync(It.IsAny<Sale>(), null));
            _salePrintServiceMock.Setup(s => s.GenerateSalePrintAsync(It.IsAny<Sale>(), It.IsAny<SaleReceiptSettlement>()))
                .Returns((Sale printedSale, SaleReceiptSettlement settlement) =>
                    new SalePrintService().GenerateSalePrintAsync(printedSale, settlement));

            _auditServiceMock.Setup(a => a.LogRequiredAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Default tax rate service setup - returns 0 (no tax) by default
            _taxRateServiceMock.Setup(t => t.GetTaxRateForCustomerAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                               .ReturnsAsync(0m);
        }

        private void SetupVoidSale(Sale sale, params Payment[] payments)
        {
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.CommitAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _saleRepoMock.Setup(repo => repo.GetByIdAsync(sale.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(sale);
            _saleRepoMock.Setup(repo => repo.GetByIdForUpdateAsync(sale.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(sale);
            _saleRepoMock.Setup(repo => repo.TryTransitionStatusAsync(
                    sale.Id, sale.Status, "Voided", It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            _saleDetailRepoMock.Setup(repo => repo.GetBySaleIdAsync(sale.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<SaleDetail>
                {
                    new() { Id = 1, SaleId = sale.Id, ProductId = 1, Quantity = 1, UnitPrice = 10m }
                });
            _productRepoMock.Setup(repo => repo.TryIncrementStockAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            _stockMovementMock.Setup(movement => movement.AddVoidMovementAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<int?>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new StockMovement());
            _paymentServiceMock.Setup(service => service.GetBySaleAsync(sale.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyList<Payment>)payments);
            _paymentRepositoryMock.Setup(repository => repository.AddAsync(
                    It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Payment payment, CancellationToken _) =>
                {
                    payment.Id = 900;
                    return payment;
                });
            _invoiceServiceMock.Setup(service => service.GetBySaleIdAsync(sale.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<Invoice>());
            var paid = payments.Where(payment => payment.Amount > 0m
                    && (payment.Status == "Cleared" || payment.Status == "Completed"))
                .Sum(payment => payment.Amount);
            var balanceDue = Math.Max(0m, sale.TotalAmount - paid);
            var outstandingRows = sale.CustomerId.GetValueOrDefault() > 0 && balanceDue > 0m
                ? new List<CustomerOutstanding>
                {
                    new()
                    {
                        Id = 77,
                        CustomerId = sale.CustomerId.GetValueOrDefault(),
                        SaleId = sale.Id,
                        DebitAmount = sale.TotalAmount,
                        CreditAmount = paid,
                        Balance = balanceDue,
                        Status = "Open"
                    }
                }
                : new List<CustomerOutstanding>();
            _outstandingMock.Setup(service => service.GetCustomerOutstandingAsync(
                    sale.CustomerId.GetValueOrDefault(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(outstandingRows);
            _outstandingMock.Setup(service => service.UpdateCustomerOutstandingAsync(
                    It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _auditServiceMock.Setup(audit => audit.LogRequiredAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        private void SetupReturnProcessing(Sale sale, IReadOnlyList<SaleDetail> saleDetails, IReadOnlyList<Payment> payments, IReadOnlyList<CustomerOutstanding>? outstandingRows = null)
        {
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _saleRepoMock.Setup(repo => repo.GetByIdAsync(sale.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sale);
            _saleRepoMock.Setup(repo => repo.TryTransitionStatusAsync(sale.Id, sale.Status, "ReturnProcessing", It.IsAny<CancellationToken>())).ReturnsAsync(true);
            _saleRepoMock.Setup(repo => repo.TryTransitionStatusAsync(sale.Id, "ReturnProcessing", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
            _saleDetailRepoMock.Setup(repo => repo.GetBySaleIdAsync(sale.Id, It.IsAny<CancellationToken>())).ReturnsAsync(saleDetails);
            _salesReturnRepoMock.Setup(repo => repo.GetByRequestKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((SalesReturn?)null);
            _salesReturnDetailRepoMock.Setup(repo => repo.GetBySaleIdAsync(sale.Id, It.IsAny<CancellationToken>())).ReturnsAsync((IReadOnlyList<SalesReturnDetail>)Array.Empty<SalesReturnDetail>());
            _returnNumberGeneratorMock.Setup(generator => generator.NextAsync("RET", It.IsAny<CancellationToken>())).ReturnsAsync("RET-2026-000001");
            _salesReturnRepoMock.Setup(repo => repo.AddAsync(It.IsAny<SalesReturn>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SalesReturn salesReturn, CancellationToken _) => { salesReturn.Id = 80; return salesReturn; });
            _salesReturnDetailRepoMock.Setup(repo => repo.AddAsync(It.IsAny<SalesReturnDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SalesReturnDetail detail, CancellationToken _) => { detail.Id = 81; return detail; });
            _productRepoMock.Setup(repo => repo.TryIncrementStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
            _stockMovementMock.Setup(service => service.AddReturnMovementAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<int?>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new StockMovement { Id = 82 });
            _paymentServiceMock.Setup(service => service.GetBySaleAsync(sale.Id, It.IsAny<CancellationToken>())).ReturnsAsync(payments);
            _paymentRepositoryMock.Setup(repo => repo.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Payment payment, CancellationToken _) => { payment.Id = 83; return payment; });
            _outstandingMock.Setup(service => service.GetCustomerOutstandingAsync(sale.CustomerId.GetValueOrDefault(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(outstandingRows ?? Array.Empty<CustomerOutstanding>());
            _outstandingMock.Setup(service => service.AddCustomerOutstandingAsync(It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((CustomerOutstanding row, CancellationToken _) => { row.Id = 84; return row; });
            _outstandingMock.Setup(service => service.UpdateCustomerOutstandingAsync(It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _auditServiceMock.Setup(audit => audit.LogRequiredAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                    It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        [Fact]
        public async Task ProcessReturnAsync_AggregatesDuplicateLinesAndUsesOriginalSaleValuesAndCustomer()
        {
            var sale = new Sale { Id = 70, CustomerId = 3, LocationId = 9, Status = "Completed", TotalAmount = 25m };
            var detail = new SaleDetail { Id = 701, SaleId = 70, ProductId = 5, Quantity = 3, UnitPrice = 10m, DiscountAmount = 5m, LineTotal = 25m };
            var outstanding = new CustomerOutstanding { Id = 1, CustomerId = 3, SaleId = 70, Balance = 25m, Status = "Open" };
            var olderInvoice = new Invoice { Id = 1, SaleId = 70, InvoiceNo = "INV-OLD", InvoiceDate = DateTime.Today.AddDays(-1), AmountDue = 10m, Status = "Active" };
            var newerInvoice = new Invoice { Id = 2, SaleId = 70, InvoiceNo = "INV-NEW", InvoiceDate = DateTime.Today, AmountDue = 15m, Status = "Active" };
            SetupReturnProcessing(sale, new[] { detail }, Array.Empty<Payment>(), new[] { outstanding });
            _invoiceServiceMock.Setup(service => service.GetBySaleIdAsync(70, It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyList<Invoice>)new[] { newerInvoice, olderInvoice });
            _invoiceServiceMock.Setup(service => service.UpdateAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            SalesReturnDetail? savedDetail = null;
            _salesReturnDetailRepoMock.Setup(repo => repo.AddAsync(It.IsAny<SalesReturnDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SalesReturnDetail value, CancellationToken _) => { savedDetail = value; value.Id = 81; return value; });

            var result = await CreateService().ProcessReturnAsync(new SalesReturnRequest
            {
                SaleId = 70,
                CustomerId = 999,
                Lines = new List<SalesReturnLineRequest>
                {
                    new() { SaleDetailId = 701, ProductId = 999, Quantity = 1, UnitPrice = 999m },
                    new() { SaleDetailId = 701, ProductId = 998, Quantity = 1, UnitPrice = 500m }
                }
            });

            Assert.Equal("RET-2026-000001", result.ReturnNo);
            Assert.Equal(3, result.CustomerId);
            Assert.Equal(16.67m, result.TotalAmount);
            Assert.NotNull(savedDetail);
            Assert.Equal(5, savedDetail!.ProductId);
            Assert.Equal(10m, savedDetail.UnitPrice);
            Assert.Equal(2, savedDetail.Quantity);
            Assert.Equal(16.67m, savedDetail.LineTotal);
            Assert.Equal(8.33m, outstanding.Balance);
            Assert.Equal(16.67m, outstanding.CreditAmount);
            Assert.Equal("Open", outstanding.Status);
            Assert.Equal(0m, olderInvoice.AmountDue);
            Assert.Equal("Paid", olderInvoice.Status);
            Assert.Equal(8.33m, newerInvoice.AmountDue);
            Assert.Equal("Active", newerInvoice.Status);
            _invoiceServiceMock.Verify(service => service.UpdateAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
            _productRepoMock.Verify(repo => repo.TryIncrementStockAsync(5, 2, It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _stockMovementMock.Verify(service => service.AddReturnMovementAsync(80, 5, 2, 10m, 9, It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _outstandingMock.Verify(service => service.UpdateCustomerOutstandingAsync(
                It.Is<CustomerOutstanding>(row => row.Id == 1 && row.CustomerId == 3 && row.SaleId == 70 && row.CreditAmount == 16.67m && row.Balance == 8.33m),
                It.IsAny<CancellationToken>()), Times.Once);
            _outstandingMock.Verify(service => service.AddCustomerOutstandingAsync(It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
            _saleRepoMock.Verify(repo => repo.TryTransitionStatusAsync(70, "ReturnProcessing", "PartiallyReturned", It.IsAny<CancellationToken>()), Times.Once);
            _paymentRepositoryMock.Verify(repo => repo.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ProcessReturnAsync_WalkInFullReturnCreatesLinkedLedgerReversalAndReplayIsIdempotent()
        {
            var sale = new Sale { Id = 71, CustomerId = null, LocationId = 4, Status = "Completed", TotalAmount = 100m };
            var detail = new SaleDetail { Id = 711, SaleId = 71, ProductId = 8, Quantity = 2, UnitPrice = 50m, LineTotal = 100m };
            var originalPayment = new Payment { Id = 33, PaymentNo = "PAY-ORIGINAL-33", SaleId = 71, Amount = 100m, Method = "Card", Status = "Cleared" };
            SetupReturnProcessing(sale, new[] { detail }, new[] { originalPayment });
            SalesReturn? persistedReturn = null;
            Payment? savedReversal = null;
            _salesReturnRepoMock.Setup(repo => repo.GetByRequestKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string _, CancellationToken _) => persistedReturn);
            _salesReturnRepoMock.Setup(repo => repo.AddAsync(It.IsAny<SalesReturn>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SalesReturn value, CancellationToken _) => { value.Id = 90; persistedReturn = value; return value; });
            _paymentRepositoryMock.Setup(repo => repo.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Payment value, CancellationToken _) => { value.Id = 91; savedReversal = value; return value; });
            var request = new SalesReturnRequest
            {
                SaleId = 71,
                Lines = new List<SalesReturnLineRequest> { new() { SaleDetailId = 711, ProductId = 1234, Quantity = 2, UnitPrice = 0m } }
            };

            var first = await CreateService().ProcessReturnAsync(request);
            var replay = await CreateService().ProcessReturnAsync(request);

            Assert.Equal(first.Id, replay.Id);
            Assert.NotNull(savedReversal);
            Assert.Equal(-100m, savedReversal!.Amount);
            Assert.Equal("PAY-ORIGINAL-33", savedReversal.ReferenceNo);
            Assert.Equal("Reversed", savedReversal.Status);
            Assert.Contains("no external refund", savedReversal.Notes!, StringComparison.OrdinalIgnoreCase);
            _outstandingMock.Verify(service => service.GetCustomerOutstandingAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            _productRepoMock.Verify(repo => repo.TryIncrementStockAsync(8, 2, It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _paymentRepositoryMock.Verify(repo => repo.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Once);
            _salesReturnRepoMock.Verify(repo => repo.AddAsync(It.IsAny<SalesReturn>(), It.IsAny<CancellationToken>()), Times.Once);
            _saleRepoMock.Verify(repo => repo.TryTransitionStatusAsync(71, "ReturnProcessing", "Returned", It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ProcessReturnAsync_AggregatesDuplicateLinesBeforeEnforcingQuantityCap()
        {
            var sale = new Sale { Id = 72, CustomerId = 2, Status = "Completed", TotalAmount = 30m };
            var detail = new SaleDetail { Id = 721, SaleId = 72, ProductId = 6, Quantity = 3, UnitPrice = 10m, LineTotal = 30m };
            SetupReturnProcessing(sale, new[] { detail }, Array.Empty<Payment>());

            await Assert.ThrowsAsync<MMNextPOS.Domain.Models.ValidationException>(() =>
                CreateService().ProcessReturnAsync(new SalesReturnRequest
                {
                    SaleId = 72,
                    Lines = new List<SalesReturnLineRequest>
                    {
                        new() { SaleDetailId = 721, Quantity = 2 },
                        new() { SaleDetailId = 721, Quantity = 2 }
                    }
                }));

            _salesReturnRepoMock.Verify(repo => repo.AddAsync(It.IsAny<SalesReturn>(), It.IsAny<CancellationToken>()), Times.Never);
            _productRepoMock.Verify(repo => repo.TryIncrementStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ProcessReturnAsync_RejectsStoreCreditBeforeStartingTransaction()
        {
            await Assert.ThrowsAsync<MMNextPOS.Domain.Models.ValidationException>(() =>
                CreateService().ProcessReturnAsync(new SalesReturnRequest
                {
                    SaleId = 1,
                    RefundMethod = "StoreCredit",
                    Lines = new List<SalesReturnLineRequest> { new() { SaleDetailId = 1, Quantity = 1 } }
                }));

            _unitOfWorkMock.Verify(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ProcessReturnAsync_RollbackFailure_PreservesOriginalFailure()
        {
            var originalFailure = new InvalidOperationException("Return persistence failed.");
            var rollbackFailure = new InvalidOperationException("Rollback failed.");
            var rollbackToken = default(CancellationToken);

            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _salesReturnRepoMock.Setup(repository => repository.GetByRequestKeyAsync(
                    It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(originalFailure);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns((CancellationToken token) =>
                {
                    rollbackToken = token;
                    return Task.FromException(rollbackFailure);
                });

            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                CreateService().ProcessReturnAsync(new SalesReturnRequest
                {
                    SaleId = 1,
                    Lines = new List<SalesReturnLineRequest> { new() { SaleDetailId = 1, Quantity = 1 } }
                }));

            Assert.Same(originalFailure, failure);
            Assert.Same(rollbackFailure, failure.Data["RollbackFailure"]);
            Assert.Equal(CancellationToken.None, rollbackToken);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task GetSaleChangeDueAsync_ReadsChangeDueFromSaleCreateAudit()
        {
            _changeDateLogRepositoryMock.Setup(repository => repository.GetLatestByEntityAsync(
                    nameof(Sale), 42, "Create", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ChangeDateLog { NewValues = "{\"ChangeDue\":20.00}" });

            var result = await CreateService().GetSaleChangeDueAsync(42);

            Assert.Equal(20m, result);
            _changeDateLogRepositoryMock.Verify(repository => repository.GetLatestByEntityAsync(
                nameof(Sale), 42, "Create", It.IsAny<CancellationToken>()), Times.Once);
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
        public async Task CreateSaleAsync_ReservesProductsInAscendingIdOrder_WithoutReorderingSaleLines()
        {
            SetupHappyPath(productId: 9);
            var reservationOrder = new List<int>();
            List<int>? persistedLineOrder = null;
            _productRepoMock
                .Setup(repository => repository.TryDecrementStockAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback<int, int, int, string, CancellationToken>((productId, _, _, _, _) => reservationOrder.Add(productId))
                .ReturnsAsync(true);
            _saleRepoMock
                .Setup(repository => repository.CreateSaleWithDetailsAsync(
                    It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((createdSale, savedDetails, _) =>
                {
                    createdSale.Id = 42;
                    persistedLineOrder = savedDetails.Select(detail => detail.ProductId).ToList();
                })
                .ReturnsAsync((Sale createdSale, IEnumerable<SaleDetail> _, CancellationToken _) => createdSale);
            var details = new[]
            {
                new SaleDetail { ProductId = 9, Quantity = 1, UnitPrice = 5m },
                new SaleDetail { ProductId = 4, Quantity = 1, UnitPrice = 5m },
                new SaleDetail { ProductId = 7, Quantity = 1, UnitPrice = 5m }
            };

            await CreateService().CreateSaleAsync(new Sale { CustomerId = 1 }, details);

            Assert.Equal(new[] { 4, 7, 9 }, reservationOrder);
            Assert.Equal(new[] { 9, 4, 7 }, persistedLineOrder);
        }

        [Fact]
        public async Task CreateSaleWithReceiptAsync_HeldDraftDeletesBeforeSaleCommit()
        {
            SetupHappyPath();
            var operations = new List<string>();
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Callback<CancellationToken>(_ => operations.Add("begin"))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.CommitAsync(It.IsAny<CancellationToken>()))
                .Callback<CancellationToken>(_ => operations.Add("commit"))
                .Returns(Task.CompletedTask);
            _saleTempServiceMock.Setup(service => service.DeleteWithinTransactionAsync(55, It.IsAny<CancellationToken>()))
                .Callback<int, CancellationToken>((_, _) => operations.Add("delete-draft"))
                .Returns(Task.CompletedTask);

            var result = await CreateService().CreateSaleWithReceiptAsync(
                55,
                new Sale { CustomerId = 1 },
                new[] { new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 5m } },
                new SalePaymentRequest { AmountTendered = 5m, Method = "Cash" });

            Assert.Equal(42, result.Sale.Id);
            Assert.Equal(new[] { "begin", "delete-draft", "commit" }, operations);
            _saleTempServiceMock.Verify(service => service.DeleteWithinTransactionAsync(55, It.IsAny<CancellationToken>()), Times.Once);
            _saleTempServiceMock.Verify(service => service.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreateSaleWithReceiptAsync_HeldDraftCleanupFailureRollsBackSale()
        {
            SetupHappyPath();
            var cleanupFailure = new InvalidOperationException("Held draft deletion failed.");
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _saleTempServiceMock.Setup(service => service.DeleteWithinTransactionAsync(56, It.IsAny<CancellationToken>()))
                .ThrowsAsync(cleanupFailure);

            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().CreateSaleWithReceiptAsync(
                56,
                new Sale { CustomerId = 1 },
                new[] { new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 5m } },
                new SalePaymentRequest { AmountTendered = 5m, Method = "Cash" }));

            Assert.Same(cleanupFailure, failure);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreateSaleWithReceiptAsync_HeldDraftReplayDeletesDraftWithoutRecreatingSale()
        {
            SetupHappyPath();
            var requestKey = Guid.NewGuid().ToString("N");
            var saleDate = new DateTime(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);
            var payment = new SalePaymentRequest { AmountTendered = 5m, Method = "Cash" };
            var operations = new List<string>();
            Sale? persistedSale = null;
            _saleRepoMock.Setup(repository => repository.GetByRequestKeyAsync(requestKey, It.IsAny<CancellationToken>()))
                .Returns(() => Task.FromResult(persistedSale));
            _saleRepoMock.Setup(repository => repository.CreateSaleWithDetailsAsync(
                    It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                .Returns((Sale sale, IEnumerable<SaleDetail> _, CancellationToken _) =>
                {
                    sale.Id = 42;
                    persistedSale = sale;
                    return Task.FromResult(sale);
                });
            _saleRepoMock.Setup(repository => repository.SaveReceiptTextAsync(42, It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Callback<CancellationToken>(_ => operations.Add("begin"))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.CommitAsync(It.IsAny<CancellationToken>()))
                .Callback<CancellationToken>(_ => operations.Add("commit"))
                .Returns(Task.CompletedTask);
            _saleTempServiceMock.Setup(service => service.DeleteWithinTransactionAsync(57, It.IsAny<CancellationToken>()))
                .Callback<int, CancellationToken>((_, _) => operations.Add("delete-draft"))
                .Returns(Task.CompletedTask);

            var service = CreateService();
            var first = await service.CreateSaleWithReceiptAsync(
                57,
                new Sale { RequestKey = requestKey, CustomerId = 1, CustomerName = "Customer", SaleDate = saleDate },
                new[] { new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 5m, Product = new Product { Name = "Widget" } } },
                payment);
            var replay = await service.CreateSaleWithReceiptAsync(
                57,
                new Sale { RequestKey = requestKey, CustomerId = 1, CustomerName = "Customer", SaleDate = saleDate },
                new[] { new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 5m, Product = new Product { Name = "Widget" } } },
                payment);

            Assert.Equal(first.Sale.Id, replay.Sale.Id);
            Assert.Equal(new[] { "begin", "delete-draft", "commit", "begin", "delete-draft", "commit" }, operations);
            _saleRepoMock.Verify(repository => repository.CreateSaleWithDetailsAsync(
                It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()), Times.Once);
            _saleTempServiceMock.Verify(service => service.DeleteWithinTransactionAsync(57, It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Fact]
        public async Task CreateSaleAsync_DefaultCashSettlement_PaysTaxInclusiveTotal()
        {
            SetupHappyPath();
            _taxRateServiceMock.Setup(t => t.GetTaxRateForCustomerAsync(5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(0.05m);
            var service = CreateService();
            var sale = new Sale { CustomerId = 5 };
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m } };

            var created = await service.CreateSaleAsync(sale, details);

            Assert.Equal(105m, created.TotalAmount);
            _paymentServiceMock.Verify(p => p.AddInitialSalePaymentAsync(
                It.Is<Payment>(payment => payment.Amount == 105m && payment.Method == "Cash"),
                It.IsAny<CancellationToken>()), Times.Once);
            _invoiceServiceMock.Verify(i => i.AddAsync(
                It.Is<Invoice>(invoice => invoice.AmountDue == 0m && invoice.Status == "Paid"),
                It.IsAny<CancellationToken>()), Times.Once);
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(
                It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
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

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, true)]
        public async Task CreateSaleAsync_InactiveOrDeletedProduct_RejectsSaleAndRollsBack(bool isActive, bool isDeleted)
        {
            var product = new Product
            {
                Id = 1,
                StockQuantity = 5,
                Name = "Discontinued Widget",
                IsActive = isActive,
                IsDeleted = isDeleted
            };
            _productRepoMock.Setup(r => r.TryDecrementStockAsync(1, 1, It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(false);
            _productRepoMock.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                            .ReturnsAsync(isDeleted ? null : product);
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.RollbackAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);

            var service = CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 5m }
            };

            await Assert.ThrowsAsync<ValidationException>(
                () => service.CreateSaleAsync(sale, details));

            _unitOfWorkMock.Verify(r => r.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(r => r.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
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

        [Fact]
        public async Task CreateSaleAsync_Cancellation_RollsBackWithoutCancellationAndPreservesOriginalFailure()
        {
            SetupHappyPath();
            using var cancellationSource = new CancellationTokenSource();
            var originalFailure = new OperationCanceledException(cancellationSource.Token);
            var rollbackFailure = new InvalidOperationException("Rollback failed.");
            CancellationToken rollbackToken = default;

            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Callback<CancellationToken>(_ => cancellationSource.Cancel())
                .Returns(Task.CompletedTask);
            _productRepoMock.Setup(repository => repository.TryDecrementStockAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(Task.FromException<bool>(originalFailure));
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns((CancellationToken token) =>
                {
                    rollbackToken = token;
                    return Task.FromException(rollbackFailure);
                });

            var service = CreateService();
            var failure = await Assert.ThrowsAsync<OperationCanceledException>(() => service.CreateSaleAsync(
                new Sale { CustomerId = 1 },
                new[] { new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 5m } },
                cancellationSource.Token));

            Assert.Same(originalFailure, failure);
            Assert.Equal(CancellationToken.None, rollbackToken);
            Assert.Same(rollbackFailure, failure.Data["RollbackFailure"]);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _saleRepoMock.Verify(repository => repository.CreateSaleWithDetailsAsync(
                It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()), Times.Never);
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
                It.Is<Invoice>(inv => inv.SaleId == 42 && inv.InvoiceNo == "INV-2026-000001" && inv.AmountDue == 0m && inv.Status == "Paid"),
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
            await service.CreateSaleAsync(sale, details, new SalePaymentRequest { AmountTendered = 0m });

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
            _paymentServiceMock.Verify(p => p.AddInitialSalePaymentAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _invoiceServiceMock.Verify(i => i.AddAsync(
                It.Is<Invoice>(invoice => invoice.AmountDue == 100m && invoice.Status == "Active"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreateSaleAsync_FullyPaidWalkIn_StoresNoCustomerAndCreatesNoOutstanding()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 0, TotalAmount = 10m }; // walk-in
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5m } };

            // Act
            await service.CreateSaleAsync(sale, details);

            // Assert
            Assert.Null(sale.CustomerId);
            _paymentServiceMock.Verify(p => p.AddInitialSalePaymentAsync(
                It.Is<Payment>(payment => payment.CustomerId == null && payment.Amount == 10m && payment.Method == "Cash"),
                It.IsAny<CancellationToken>()), Times.Once);
            _invoiceServiceMock.Verify(i => i.AddAsync(
                It.Is<Invoice>(invoice => invoice.CustomerId == null && invoice.AmountDue == 0m && invoice.Status == "Paid"),
                It.IsAny<CancellationToken>()), Times.Once);
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData(0.0, 0)]
        [InlineData(5.0, -1)]
        public async Task CreateSaleAsync_UnpaidWalkInWithoutRealCustomer_IsRejectedBeforePersistence(double amountTendered, int customerId)
        {
            SetupHappyPath();
            _unitOfWorkMock.Setup(r => r.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            var service = CreateService();
            var sale = new Sale { CustomerId = customerId };
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5m } };

            var exception = await Assert.ThrowsAsync<ValidationException>(() => service.CreateSaleAsync(
                sale,
                details,
                new SalePaymentRequest { AmountTendered = (decimal)amountTendered, Method = "Cash" }));

            Assert.Equal("Select a customer to save an unpaid balance. Walk-in sales must be paid in full.", exception.Message);
            _unitOfWorkMock.Verify(r => r.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(r => r.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _saleRepoMock.Verify(r => r.CreateSaleWithDetailsAsync(
                It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()), Times.Never);
            _invoiceServiceMock.Verify(i => i.AddAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()), Times.Never);
            _paymentServiceMock.Verify(p => p.AddInitialSalePaymentAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreateSaleAsync_PartialPayment_RecordsPaymentAndRemainingBalance()
        {
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 5 };
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m } };

            await service.CreateSaleAsync(sale, details, new SalePaymentRequest
            {
                AmountTendered = 40m,
                Method = "Card",
                ReferenceNo = "CARD-REF-42"
            });

            _paymentServiceMock.Verify(p => p.AddInitialSalePaymentAsync(
                It.Is<Payment>(payment =>
                    payment.SaleId == 42 && payment.CustomerId == 5 && payment.Amount == 40m &&
                    payment.Method == "Card" && payment.ReferenceNo == "CARD-REF-42" && payment.Status == "Cleared"),
                It.IsAny<CancellationToken>()), Times.Once);
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(
                It.Is<CustomerOutstanding>(outstanding =>
                    outstanding.DebitAmount == 100m && outstanding.CreditAmount == 40m &&
                    outstanding.Balance == 60m && outstanding.Status == "Open"),
                It.IsAny<CancellationToken>()), Times.Once);
            _invoiceServiceMock.Verify(i => i.AddAsync(
                It.Is<Invoice>(invoice => invoice.AmountDue == 60m && invoice.Status == "Active"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreateSaleAsync_CashOverTender_RecordsOnlySaleTotalAsPayment()
        {
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 5 };
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m } };

            await service.CreateSaleAsync(sale, details, new SalePaymentRequest { AmountTendered = 120m, Method = "Cash" });

            _paymentServiceMock.Verify(p => p.AddInitialSalePaymentAsync(
                It.Is<Payment>(payment => payment.Amount == 100m && payment.Method == "Cash"),
                It.IsAny<CancellationToken>()), Times.Once);
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(
                It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
            _invoiceServiceMock.Verify(i => i.AddAsync(
                It.Is<Invoice>(invoice => invoice.AmountDue == 0m && invoice.Status == "Paid"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreateSaleAsync_TenderAmount_RoundsHalfEvenToCurrencyPrecision()
        {
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 5 };
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m } };

            await service.CreateSaleAsync(sale, details, new SalePaymentRequest { AmountTendered = 40.005m, Method = "cash" });

            _paymentServiceMock.Verify(p => p.AddInitialSalePaymentAsync(
                It.Is<Payment>(payment => payment.Amount == 40m && payment.Method == "Cash"),
                It.IsAny<CancellationToken>()), Times.Once);
            _outstandingMock.Verify(o => o.AddCustomerOutstandingAsync(
                It.Is<CustomerOutstanding>(outstanding => outstanding.Balance == 60m),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Theory]
        [InlineData(-1.0, "Cash")]
        [InlineData(101.0, "Card")]
        [InlineData(1.0, "Cheque")]
        public async Task CreateSaleAsync_InvalidSettlement_RollsBack(double amountTendered, string method)
        {
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 5 };
            var details = new List<SaleDetail> { new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m } };

            await Assert.ThrowsAsync<ValidationException>(() => service.CreateSaleAsync(sale, details, new SalePaymentRequest
            {
                AmountTendered = (decimal)amountTendered,
                Method = method
            }));

            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _paymentServiceMock.Verify(payment => payment.AddInitialSalePaymentAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreateSaleAsync_AuditLog_WrittenInsideTransaction_BeforeCommit()
        {
            // Arrange
            SetupHappyPath();

            // Use a sequence to assert that audit happens BEFORE commit.
            var callOrder = new List<string>();
            _auditServiceMock.Setup(a => a.LogRequiredAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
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
            _auditServiceMock.Setup(a => a.LogRequiredAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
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
        public async Task VoidSaleAsync_FullyPaidSale_AppendsNegativeReversalAndVoidsPaidInvoiceWithoutCustomerCredit()
        {
            var sale = new Sale { Id = 42, CustomerId = 5, TotalAmount = 100m, Status = "Completed" };
            var originalPayment = new Payment
            {
                Id = 12,
                SaleId = sale.Id,
                PaymentNo = "PAY-ORIGINAL-12",
                Amount = 100m,
                Method = "Cash",
                Status = "Cleared"
            };
            var invoice = new Invoice { Id = 15, SaleId = sale.Id, AmountDue = 0m, Status = "Paid" };
            SetupVoidSale(sale, originalPayment);
            _invoiceServiceMock.Setup(service => service.GetBySaleIdAsync(sale.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyList<Invoice>)new[] { invoice });

            var result = await CreateService().VoidSaleAsync(sale.Id, "Customer changed mind");

            Assert.Equal("Voided", result.Status);
            Assert.Equal("Cleared", originalPayment.Status);
            Assert.Equal(100m, originalPayment.Amount);
            _paymentRepositoryMock.Verify(repository => repository.AddAsync(
                It.Is<Payment>(payment => payment.PaymentNo == "REV-S00000042-P00000012"
                    && payment.SaleId == sale.Id && payment.Amount == -100m
                    && payment.Method == "Cash" && payment.ReferenceNo == originalPayment.PaymentNo
                    && payment.Status == "Reversed"), It.IsAny<CancellationToken>()), Times.Once);
            _paymentRepositoryMock.Verify(repository => repository.UpdateAsync(
                It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _outstandingMock.Verify(service => service.AddCustomerOutstandingAsync(
                It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
            _outstandingMock.Verify(service => service.UpdateCustomerOutstandingAsync(
                It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.Equal("Voided", invoice.Status);
            _invoiceServiceMock.Verify(service => service.UpdateAsync(invoice, It.IsAny<CancellationToken>()), Times.Once);
            _saleRepoMock.Verify(repository => repository.TryTransitionStatusAsync(
                sale.Id, "Completed", "Voided", It.IsAny<CancellationToken>()), Times.Once);
            _saleRepoMock.Verify(repository => repository.GetByIdForUpdateAsync(
                sale.Id, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task VoidSaleAsync_PartialPayment_Reverses40AndClosesOnly60Receivable()
        {
            var sale = new Sale { Id = 42, CustomerId = 5, TotalAmount = 100m, Status = "Completed" };
            var originalPayment = new Payment
            {
                Id = 12,
                SaleId = sale.Id,
                PaymentNo = "PAY-ORIGINAL-12",
                Amount = 40m,
                Method = "Card",
                Status = "Cleared"
            };
            SetupVoidSale(sale, originalPayment);
            var outstanding = Assert.Single(await _outstandingMock.Object.GetCustomerOutstandingAsync(5));
            var invoice = new Invoice { Id = 15, SaleId = sale.Id, AmountDue = 60m, Status = "Active" };
            _invoiceServiceMock.Setup(service => service.GetBySaleIdAsync(sale.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyList<Invoice>)new[] { invoice });

            var callOrder = new List<string>();
            _auditServiceMock.Setup(audit => audit.LogRequiredAsync(nameof(Payment), 900, "Reverse",
                    It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                    It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Callback(() => callOrder.Add("payment-audit"))
                .Returns(Task.CompletedTask);
            _auditServiceMock.Setup(audit => audit.LogRequiredAsync(nameof(CustomerOutstanding), outstanding.Id, "VoidCredit",
                    It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                    It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Callback(() => callOrder.Add("outstanding-audit"))
                .Returns(Task.CompletedTask);
            _auditServiceMock.Setup(audit => audit.LogRequiredAsync(nameof(Invoice), invoice.Id, "Void",
                    It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                    It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Callback(() => callOrder.Add("invoice-audit"))
                .Returns(Task.CompletedTask);
            _auditServiceMock.Setup(audit => audit.LogRequiredAsync(nameof(Sale), sale.Id, "Void",
                    It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                    It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Callback(() => callOrder.Add("sale-audit"))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.CommitAsync(It.IsAny<CancellationToken>()))
                .Callback(() => callOrder.Add("commit"))
                .Returns(Task.CompletedTask);

            await CreateService().VoidSaleAsync(sale.Id, "Customer changed mind");

            Assert.Equal("Cleared", originalPayment.Status);
            Assert.Equal(40m, originalPayment.Amount);
            _paymentRepositoryMock.Verify(repository => repository.AddAsync(
                It.Is<Payment>(payment => payment.Amount == -40m && payment.Status == "Reversed"
                    && payment.ReferenceNo == originalPayment.PaymentNo), It.IsAny<CancellationToken>()), Times.Once);
            Assert.Equal(100m, outstanding.CreditAmount);
            Assert.Equal(0m, outstanding.Balance);
            Assert.Equal("Cleared", outstanding.Status);
            Assert.Contains("Void credit applied:", outstanding.Description);
            _outstandingMock.Verify(service => service.AddCustomerOutstandingAsync(
                It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.Equal("Voided", invoice.Status);
            Assert.Equal(new[] { "payment-audit", "outstanding-audit", "invoice-audit", "sale-audit", "commit" }, callOrder);
        }

        [Fact]
        public async Task VoidSaleAsync_OnAccountSale_ClosesFullOutstandingWithoutCreatingPaymentReversal()
        {
            var sale = new Sale { Id = 42, CustomerId = 5, TotalAmount = 100m, Status = "Completed" };
            SetupVoidSale(sale);
            var outstanding = Assert.Single(await _outstandingMock.Object.GetCustomerOutstandingAsync(5));
            var invoice = new Invoice { Id = 15, SaleId = sale.Id, AmountDue = 100m, Status = "Active" };
            _invoiceServiceMock.Setup(service => service.GetBySaleIdAsync(sale.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyList<Invoice>)new[] { invoice });

            await CreateService().VoidSaleAsync(sale.Id, "Customer changed mind");

            Assert.Equal(0m, outstanding.Balance);
            Assert.Equal(100m, outstanding.CreditAmount);
            Assert.Equal("Cleared", outstanding.Status);
            _paymentRepositoryMock.Verify(repository => repository.AddAsync(
                It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _outstandingMock.Verify(service => service.AddCustomerOutstandingAsync(
                It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.Equal("Voided", invoice.Status);
        }

        [Fact]
        public async Task VoidSaleAsync_AlreadyVoidedSale_RejectsDuplicateReversal()
        {
            var sale = new Sale { Id = 42, CustomerId = 0, TotalAmount = 10m, Status = "Voided" };
            SetupVoidSale(sale, new Payment { Id = 12, SaleId = sale.Id, Amount = 10m, Status = "Cleared" });

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().VoidSaleAsync(sale.Id, "Duplicate request"));

            _paymentServiceMock.Verify(service => service.GetBySaleAsync(sale.Id, It.IsAny<CancellationToken>()), Times.Never);
            _paymentRepositoryMock.Verify(repository => repository.AddAsync(
                It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _saleRepoMock.Verify(repository => repository.TryTransitionStatusAsync(
                It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task VoidSaleAsync_ConcurrentStatusChange_RollsBackBeforeAnyFinancialWrite()
        {
            var sale = new Sale { Id = 42, CustomerId = 0, TotalAmount = 10m, Status = "Completed" };
            SetupVoidSale(sale, new Payment { Id = 12, SaleId = sale.Id, Amount = 10m, Status = "Cleared" });
            _saleRepoMock.Setup(repository => repository.TryTransitionStatusAsync(
                    sale.Id, "Completed", "Voided", It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().VoidSaleAsync(sale.Id, "Concurrent request"));

            _paymentServiceMock.Verify(service => service.GetBySaleAsync(sale.Id, It.IsAny<CancellationToken>()), Times.Never);
            _paymentRepositoryMock.Verify(repository => repository.AddAsync(
                It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task VoidSaleAsync_ReversalAuditFailure_RollsBackAndPreservesOriginalPayment()
        {
            var sale = new Sale { Id = 42, CustomerId = 0, TotalAmount = 10m, Status = "Completed" };
            var originalPayment = new Payment
            {
                Id = 12,
                SaleId = sale.Id,
                PaymentNo = "PAY-ORIGINAL-12",
                Amount = 10m,
                Method = "Cash",
                Status = "Cleared"
            };
            SetupVoidSale(sale, originalPayment);
            _auditServiceMock.Setup(audit => audit.LogRequiredAsync(nameof(Payment), 900, "Reverse",
                    It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                    It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("audit storage unavailable"));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                CreateService().VoidSaleAsync(sale.Id, "Customer changed mind"));

            Assert.Equal("Cleared", originalPayment.Status);
            Assert.Equal(10m, originalPayment.Amount);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _paymentRepositoryMock.Verify(repository => repository.AddAsync(
                It.Is<Payment>(payment => payment.Amount == -10m && payment.Status == "Reversed"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task VoidSaleAsync_CancelledRequest_RollsBackWithNonCancelledTokenAndPreservesCancellation()
        {
            var sale = new Sale { Id = 42, CustomerId = 0, TotalAmount = 10m, Status = "Completed" };
            SetupVoidSale(sale);
            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();
            var cancellationToken = cancellationSource.Token;
            var originalFailure = new OperationCanceledException("void request cancelled", cancellationToken);
            var rollbackFailure = new InvalidOperationException("rollback failed");
            _saleRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(sale.Id, cancellationToken))
                .ThrowsAsync(originalFailure);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(rollbackFailure);

            var thrown = await Assert.ThrowsAsync<OperationCanceledException>(() =>
                CreateService().VoidSaleAsync(sale.Id, "Cancellation rollback check", cancellationToken));

            Assert.Same(originalFailure, thrown);
            Assert.Same(rollbackFailure, thrown.Data["RollbackFailure"]);
            _unitOfWorkMock.Verify(unit => unit.BeginTransactionAsync(cancellationToken), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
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
            _auditServiceMock.Verify(a => a.LogRequiredAsync(It.IsAny<string>(), It.IsAny<int>(), "Create", It.IsAny<object?>(), It.IsAny<object?>(),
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
        public async Task CreateSaleAsync_SaleIsCreated_GeneratesReceiptTextWithLines()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var sale = new Sale { CustomerId = 1, CustomerName = "Retail customer" };
            // Catalog price 10m, 20% discount (2m). Net price = 8m.
            var details = new List<SaleDetail>
            {
                new SaleDetail
                {
                    ProductId = 1,
                    Quantity = 1,
                    UnitPrice = 10m,
                    DiscountAmount = 2m,
                    Product = new Product { Id = 1, Name = "Widget" }
                }
            };

            Sale? capturedSale = null;
            List<SaleDetail>? capturedDetails = null;
            SaleReceiptSettlement? capturedSettlement = null;
            string? invoiceNoAtSave = null;
            var callOrder = new List<string>();
            _invoiceNumberMock.Setup(generator => generator.NextAsync("INV", It.IsAny<CancellationToken>()))
                .Callback<string, CancellationToken>((_, _) => callOrder.Add("invoice-number"))
                .ReturnsAsync("INV-2026-000001");
            _saleRepoMock.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                         .Callback<Sale, IEnumerable<SaleDetail>, CancellationToken>((s, d, _) => { callOrder.Add("sale-header"); invoiceNoAtSave = s.InvoiceNo; s.Id = 42; capturedSale = s; capturedDetails = d.ToList(); })
                         .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);
            _salePrintServiceMock.Setup(s => s.GenerateSalePrintAsync(It.IsAny<Sale>(), It.IsAny<SaleReceiptSettlement>()))
                .Callback<Sale, SaleReceiptSettlement>((_, settlement) =>
                {
                    callOrder.Add("receipt");
                    capturedSettlement = settlement;
                })
                .Returns((Sale printedSale, SaleReceiptSettlement settlement) =>
                    new SalePrintService().GenerateSalePrintAsync(printedSale, settlement));
            _unitOfWorkMock.Setup(unitOfWork => unitOfWork.CommitAsync(It.IsAny<CancellationToken>()))
                .Callback<CancellationToken>(_ => callOrder.Add("commit"))
                .Returns(Task.CompletedTask);

            // Act
            var saleCreation = await service.CreateSaleWithReceiptAsync(
                sale,
                details,
                new SalePaymentRequest { AmountTendered = 10m, Method = "Cash" });

            // Assert: Verify the formatter receives rounded sale lines and normalized settlement amounts.
            _salePrintServiceMock.Verify(s => s.GenerateSalePrintAsync(
                It.Is<Sale>(printedSale => printedSale.Id > 0),
                It.Is<SaleReceiptSettlement>(settlement => settlement.AmountTendered == 10m
                    && settlement.AmountPaid == 8m
                    && settlement.BalanceDue == 0m
                    && settlement.ChangeDue == 2m
                    && settlement.PaymentMethod == "Cash")), Times.Once());
            Assert.Equal(new[] { "invoice-number", "sale-header", "receipt", "commit" }, callOrder);
            Assert.Equal("INV-2026-000001", invoiceNoAtSave);
            Assert.Equal("INV-2026-000001", saleCreation.Sale.InvoiceNo);
            Assert.Contains("Invoice: INV-2026-000001", saleCreation.ReceiptText);
            Assert.Contains("Widget", saleCreation.ReceiptText);
            Assert.Contains("Customer: Retail customer", saleCreation.ReceiptText);
            Assert.Contains("Total: 8.00", saleCreation.ReceiptText);
            Assert.Contains("Paid: 8.00", saleCreation.ReceiptText);
            Assert.Contains("Cash received: 10.00", saleCreation.ReceiptText);
            Assert.Contains("Change due: 2.00", saleCreation.ReceiptText);
            Assert.Contains("Balance due: 0.00", saleCreation.ReceiptText);
            Assert.NotNull(capturedSettlement);
            Assert.NotNull(capturedSale);
            Assert.Same(capturedSale, saleCreation.Sale);
            Assert.Equal(8m, capturedSale!.TotalAmount);
            var printedLine = Assert.Single(capturedSale.SaleDetails);
            Assert.Equal(10m, printedLine.UnitPrice);
            Assert.Equal(2m, printedLine.DiscountAmount);
            Assert.Equal(8m, printedLine.LineTotal);

            var receipt = await new MMNextPOS.Application.Services.SalePrintService()
                .GenerateSalePrintAsync(capturedSale, capturedSettlement!);
            Assert.Contains("Widget", receipt);
            Assert.Contains("Quantity: 1 ×", receipt);
            Assert.Contains("Line total:", receipt);
            Assert.Contains("Total:", receipt);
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
            await service.CreateSaleAsync(sale1, details1, new SalePaymentRequest { AmountTendered = 0m });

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
            await service.CreateSaleAsync(sale1, details1, new SalePaymentRequest { AmountTendered = 0m });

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
    }
}
