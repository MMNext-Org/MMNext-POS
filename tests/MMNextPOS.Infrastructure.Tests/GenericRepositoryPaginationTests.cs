using System.Threading.Tasks;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using MySqlConnector;
using Testcontainers.MySql;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    public sealed class GenericRepositoryPaginationTests : IAsyncLifetime
    {
        private readonly MySqlContainer _container = new MySqlBuilder()
            .WithDatabase("mmnextpos_pagination_test")
            .WithUsername("test")
            .WithPassword("test")
            .WithImage("mysql:8.0")
            .WithCleanUp(true)
            .Build();

        public async Task InitializeAsync()
        {
            await _container.StartAsync();

            await using var connection = new MySqlConnection(_container.GetConnectionString());
            await connection.OpenAsync();
            await using var command = new MySqlCommand(
                "CREATE TABLE PaginationItems (Id INT NOT NULL AUTO_INCREMENT PRIMARY KEY)",
                connection);
            await command.ExecuteNonQueryAsync();
            await using var seedCommand = new MySqlCommand(
                "INSERT INTO PaginationItems (Id) VALUES (1), (2), (3)",
                connection);
            await seedCommand.ExecuteNonQueryAsync();
        }

        public async Task DisposeAsync()
        {
            await _container.DisposeAsync();
        }

        [Fact]
        public async Task GetPageAsync_OffsetBeyondInt32_ReturnsEmptyPage()
        {
            const int page = int.MaxValue;
            const int pageSize = 20;

            await using var unitOfWork = new MySqlUnitOfWork(_container.GetConnectionString());
            var repository = new GenericRepository<PaginationItem>(unitOfWork, "PaginationItems");

            var result = await repository.GetPageAsync(page, pageSize);

            Assert.Empty(result.Items);
            Assert.Equal(3, result.TotalCount);
            Assert.Equal(page, result.Page);
            Assert.Equal(pageSize, result.PageSize);
        }

        private sealed class PaginationItem
        {
            public int Id { get; set; }
        }
    }
}
