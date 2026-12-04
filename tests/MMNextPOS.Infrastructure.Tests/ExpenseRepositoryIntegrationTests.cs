using System;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    [Collection(nameof(MySqlContainerCollection))]
    public sealed class ExpenseRepositoryIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public ExpenseRepositoryIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task TryAddWithUniqueExpenseNoAsync_ExpenseNumberConflictReturnsNull()
        {
            await InitializeDatabaseAsync();
            var expenseTypeId = await SeedExpenseTypeAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IExpenseRepository>();
            var original = NewExpense("RACE-EXPENSE-001", expenseTypeId);
            await repository.AddAsync(original);

            var duplicate = await repository.TryAddWithUniqueExpenseNoAsync(NewExpense("RACE-EXPENSE-001", expenseTypeId));

            Assert.Null(duplicate);
            Assert.Equal(1, await CountExpensesAsync("RACE-EXPENSE-001"));
        }

        [Fact]
        public async Task TryAddWithUniqueExpenseNoAsync_RecurringOccurrenceConflictStillThrows()
        {
            await InitializeDatabaseAsync();
            var expenseTypeId = await SeedExpenseTypeAsync();
            var templateId = await SeedRecurringTemplateAsync(expenseTypeId);
            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IExpenseRepository>();
            var recurrenceDate = new DateTime(2026, 6, 15);
            var original = NewExpense("RACE-OCCURRENCE-001", expenseTypeId);
            original.RecurringExpenseTemplateId = templateId;
            original.RecurrenceDate = recurrenceDate;
            await repository.AddAsync(original);

            var duplicateOccurrence = NewExpense("RACE-OCCURRENCE-002", expenseTypeId);
            duplicateOccurrence.RecurringExpenseTemplateId = templateId;
            duplicateOccurrence.RecurrenceDate = recurrenceDate;
            var exception = await Assert.ThrowsAsync<MySqlException>(
                () => repository.TryAddWithUniqueExpenseNoAsync(duplicateOccurrence));

            Assert.Equal(1062, exception.Number);
        }

        private async Task InitializeDatabaseAsync()
        {
            Assert.NotNull(_fixture.Container);
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
        }

        private async Task<int> SeedExpenseTypeAsync()
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            const string sql = @"
INSERT INTO ExpenseTypes (Code, Name, IsActive, IsDeleted)
VALUES ('RACE-EXPENSE-TYPE', 'Concurrency test expense', 1, 0);
SELECT LAST_INSERT_ID();";
            return (int)await connection.ExecuteScalarAsync<long>(sql);
        }

        private async Task<int> SeedRecurringTemplateAsync(int expenseTypeId)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            const string sql = @"
INSERT INTO RecurringExpenseTemplates
    (TemplateName, ExpenseTypeId, Amount, PaymentMethod, Frequency, StartDate, NextDueDate, DayOfMonth)
VALUES
    ('Concurrency test schedule', @ExpenseTypeId, 10.00, 'Cash', 'Monthly', '2026-06-15', '2026-06-15', 15);
SELECT LAST_INSERT_ID();";
            return (int)await connection.ExecuteScalarAsync<long>(sql, new { ExpenseTypeId = expenseTypeId });
        }

        private async Task<int> CountExpensesAsync(string expenseNo)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            return await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM Expenses WHERE ExpenseNo = @ExpenseNo",
                new { ExpenseNo = expenseNo });
        }

        private static Expense NewExpense(string expenseNo, int expenseTypeId)
        {
            return new Expense
            {
                ExpenseNo = expenseNo,
                ExpenseTypeId = expenseTypeId,
                ExpenseDate = new DateTime(2026, 6, 15),
                Amount = 10m,
                PaymentMethod = "Cash"
            };
        }
    }
}
