using System;
using System.Threading.Tasks;
using Moq;
using MySqlConnector;
using MMNextPOS.Application.Services;
using MMNextPOS.Infrastructure;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public sealed class DbInvoiceNumberGeneratorTests
    {
        [Fact]
        public async Task NextAsync_WithoutActiveTransaction_ThrowsBeforeDatabaseAccess()
        {
            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.SetupGet(work => work.Transaction).Returns((MySqlTransaction?)null);
            var generator = new DbInvoiceNumberGenerator(unitOfWork.Object);

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => generator.NextAsync("INV"));

            Assert.Equal("An active transaction is required to reserve an invoice number.", exception.Message);
            unitOfWork.VerifyGet(work => work.Connection, Times.Never);
        }
    }
}
