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
    public sealed class RecurringExpenseServiceTests
    {
        private readonly Mock<IRecurringExpenseRepository> _templates = new();
        private readonly Mock<IExpenseRepository> _expenses = new();
        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<IAuditService> _audit = new();
        private readonly Mock<IUserSession> _userSession = new();

        public RecurringExpenseServiceTests()
        {
            _unitOfWork.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWork.Setup(unit => unit.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWork.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _audit.Setup(audit => audit.LogRequiredAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _expenses.Setup(repository => repository.ExpenseNoExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            _expenses.Setup(repository => repository.TryAddWithUniqueExpenseNoAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Expense expense, CancellationToken _) => expense);
        }

        [Fact]
        public async Task GenerateDueExpensesAsync_MonthlyFromDay31_ClampsFebruaryThenRestoresAnchorDay()
        {
            var template = NewTemplate(ExpenseRecurrenceFrequency.Monthly, new DateTime(2026, 1, 31), 31);
            var actor = new User { Id = 17, Username = "leo", FullName = "Leo Example" };
            _userSession.SetupGet(session => session.CurrentUser).Returns(actor);
            _templates.Setup(repository => repository.GetDueForUpdateAsync(new DateTime(2026, 3, 31), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { template });
            var created = new List<Expense>();
            _expenses.Setup(repository => repository.TryAddWithUniqueExpenseNoAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Expense expense, CancellationToken _) =>
                {
                    expense.Id = created.Count + 1;
                    created.Add(expense);
                    return expense;
                });

            var result = await CreateService().GenerateDueExpensesAsync(new DateTime(2026, 3, 31, 23, 59, 59));

            Assert.Equal(3, result.GeneratedExpenses.Count);
            Assert.Equal(new[] { 31, 28, 31 }, created.Select(expense => expense.ExpenseDate.Day));
            Assert.All(created, expense => Assert.Equal(template.Id, expense.RecurringExpenseTemplateId));
            Assert.All(created, expense => Assert.Equal(actor.Id, expense.CreatedByUserId));
            Assert.All(created, expense => Assert.Equal(expense.ExpenseDate.Date, expense.RecurrenceDate));
            Assert.Equal(new DateTime(2026, 4, 30), template.NextDueDate);
            Assert.Equal(3, _audit.Invocations.Count(invocation =>
                invocation.Method.Name == nameof(IAuditService.LogRequiredAsync) && Equals(invocation.Arguments[0], nameof(Expense))));
            Assert.Equal(1, _audit.Invocations.Count(invocation =>
                invocation.Method.Name == nameof(IAuditService.LogRequiredAsync) && Equals(invocation.Arguments[0], nameof(RecurringExpenseTemplate))));
            _audit.Verify(audit => audit.LogRequiredAsync(nameof(Expense), It.IsAny<int>(), "Create",
                It.IsAny<object?>(), It.Is<object?>(values => ((Expense)values!).CreatedByUserId == actor.Id),
                actor.Id, actor.FullName, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GenerateDueExpensesAsync_EndDateIsInclusive_ThenDeactivatesTemplate()
        {
            var template = NewTemplate(ExpenseRecurrenceFrequency.Monthly, new DateTime(2026, 9, 1), 1);
            template.EndDate = new DateTime(2026, 9, 1);
            _templates.Setup(repository => repository.GetDueForUpdateAsync(new DateTime(2026, 12, 31), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { template });
            _expenses.Setup(repository => repository.TryAddWithUniqueExpenseNoAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Expense expense, CancellationToken _) =>
                {
                    expense.Id = 9;
                    return expense;
                });

            var result = await CreateService().GenerateDueExpensesAsync(new DateTime(2026, 12, 31));

            Assert.Single(result.GeneratedExpenses);
            Assert.Equal(new DateTime(2026, 9, 1), result.GeneratedExpenses[0].ExpenseDate);
            Assert.Equal(new DateTime(2026, 10, 1), template.NextDueDate);
            Assert.False(template.IsActive);
        }

        [Fact]
        public async Task GenerateDueExpensesAsync_RepeatedRun_DoesNotRecreateProcessedOccurrence()
        {
            var dueDate = new DateTime(2026, 6, 15);
            var template = NewTemplate(ExpenseRecurrenceFrequency.Monthly, dueDate, 15);
            _templates.SetupSequence(repository => repository.GetDueForUpdateAsync(dueDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { template })
                .ReturnsAsync(Array.Empty<RecurringExpenseTemplate>());
            var addCount = 0;
            _expenses.Setup(repository => repository.TryAddWithUniqueExpenseNoAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Expense expense, CancellationToken _) =>
                {
                    expense.Id = ++addCount;
                    return expense;
                });

            var service = CreateService();
            var firstRun = await service.GenerateDueExpensesAsync(dueDate);
            var secondRun = await service.GenerateDueExpensesAsync(dueDate);

            Assert.Single(firstRun.GeneratedExpenses);
            Assert.Empty(secondRun.GeneratedExpenses);
            Assert.Equal(1, addCount);
            Assert.Equal("RE-000042-20260615", firstRun.GeneratedExpenses[0].ExpenseNo);
        }

        [Fact]
        public async Task GenerateDueExpensesAsync_ExistingExpenseNumberCollision_UsesNextAvailableSuffix()
        {
            var dueDate = new DateTime(2026, 6, 15);
            var template = NewTemplate(ExpenseRecurrenceFrequency.Monthly, dueDate, 15);
            var checkedExpenseNumbers = new List<string>();
            _templates.Setup(repository => repository.GetDueForUpdateAsync(dueDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { template });
            _expenses.Setup(repository => repository.ExpenseNoExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string expenseNo, CancellationToken _) =>
                {
                    checkedExpenseNumbers.Add(expenseNo);
                    return expenseNo is "RE-000042-20260615" or "RE-000042-20260615-2";
                });
            _expenses.Setup(repository => repository.TryAddWithUniqueExpenseNoAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Expense expense, CancellationToken _) =>
                {
                    expense.Id = 7;
                    return expense;
                });

            var result = await CreateService().GenerateDueExpensesAsync(dueDate);

            Assert.Single(result.GeneratedExpenses);
            Assert.Equal("RE-000042-20260615-3", result.GeneratedExpenses[0].ExpenseNo);
            Assert.Equal(new[]
            {
                "RE-000042-20260615",
                "RE-000042-20260615-2",
                "RE-000042-20260615-3"
            }, checkedExpenseNumbers);
            _expenses.Verify(repository => repository.TryAddWithUniqueExpenseNoAsync(
                It.Is<Expense>(expense => expense.ExpenseNo == "RE-000042-20260615-3"), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GenerateDueExpensesAsync_ExpenseNumberClaimedAfterCheck_RetriesWithNextSuffix()
        {
            var dueDate = new DateTime(2026, 6, 15);
            var template = NewTemplate(ExpenseRecurrenceFrequency.Monthly, dueDate, 15);
            var checkedExpenseNumbers = new List<string>();
            var attemptedExpenseNumbers = new List<string>();
            _templates.Setup(repository => repository.GetDueForUpdateAsync(dueDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { template });
            _expenses.Setup(repository => repository.ExpenseNoExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string expenseNo, CancellationToken _) =>
                {
                    checkedExpenseNumbers.Add(expenseNo);
                    return false;
                });
            _expenses.Setup(repository => repository.TryAddWithUniqueExpenseNoAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Expense expense, CancellationToken _) =>
                {
                    attemptedExpenseNumbers.Add(expense.ExpenseNo);
                    if (attemptedExpenseNumbers.Count == 1)
                        return null;

                    expense.Id = 8;
                    return expense;
                });

            var result = await CreateService().GenerateDueExpensesAsync(dueDate);

            Assert.Single(result.GeneratedExpenses);
            Assert.Equal("RE-000042-20260615-2", result.GeneratedExpenses[0].ExpenseNo);
            Assert.Equal(new[] { "RE-000042-20260615", "RE-000042-20260615-2" }, checkedExpenseNumbers);
            Assert.Equal(checkedExpenseNumbers, attemptedExpenseNumbers);
            _expenses.Verify(repository => repository.TryAddWithUniqueExpenseNoAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GenerateDueExpensesAsync_ExpenseInsertFailure_PropagatesAndRollsBack()
        {
            var dueDate = new DateTime(2026, 6, 15);
            var template = NewTemplate(ExpenseRecurrenceFrequency.Monthly, dueDate, 15);
            var insertFailure = new InvalidOperationException("unique recurrence occurrence rejected");
            _templates.Setup(repository => repository.GetDueForUpdateAsync(dueDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { template });
            _expenses.Setup(repository => repository.TryAddWithUniqueExpenseNoAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(insertFailure);

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => CreateService().GenerateDueExpensesAsync(dueDate));

            Assert.Same(insertFailure, exception);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task GenerateDueExpensesAsync_AuditFailure_RollsBackGeneratedExpenseAndSchedule()
        {
            var template = NewTemplate(ExpenseRecurrenceFrequency.Daily, new DateTime(2026, 5, 10), 10);
            _templates.Setup(repository => repository.GetDueForUpdateAsync(new DateTime(2026, 5, 10), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { template });
            _expenses.Setup(repository => repository.TryAddWithUniqueExpenseNoAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Expense expense, CancellationToken _) =>
                {
                    expense.Id = 3;
                    return expense;
                });
            _audit.Setup(audit => audit.LogRequiredAsync(
                    nameof(Expense), It.IsAny<int>(), "Create", It.IsAny<object?>(), It.IsAny<object?>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("audit store unavailable"));

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => CreateService().GenerateDueExpensesAsync(new DateTime(2026, 5, 10)));

            Assert.Equal("audit store unavailable", exception.Message);
            Assert.Equal(new DateTime(2026, 5, 10), template.NextDueDate);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task GenerateDueExpensesAsync_AuditAndRollbackFailures_PreservesAuditFailureAndAttachesRollbackFailure()
        {
            var dueDate = new DateTime(2026, 5, 10);
            var template = NewTemplate(ExpenseRecurrenceFrequency.Daily, dueDate, 10);
            var auditFailure = new InvalidOperationException("audit store unavailable");
            var rollbackFailure = new InvalidOperationException("rollback unavailable");
            _templates.Setup(repository => repository.GetDueForUpdateAsync(dueDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { template });
            _expenses.Setup(repository => repository.TryAddWithUniqueExpenseNoAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Expense expense, CancellationToken _) =>
                {
                    expense.Id = 5;
                    return expense;
                });
            _audit.Setup(audit => audit.LogRequiredAsync(
                    nameof(Expense), It.IsAny<int>(), "Create", It.IsAny<object?>(), It.IsAny<object?>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(auditFailure);
            _unitOfWork.Setup(unit => unit.RollbackAsync(CancellationToken.None))
                .ThrowsAsync(rollbackFailure);

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
                () => CreateService().GenerateDueExpensesAsync(dueDate));

            Assert.Same(auditFailure, thrown);
            Assert.Same(rollbackFailure, thrown.Data["RollbackFailure"]);
            _unitOfWork.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GenerateDueExpensesAsync_ScheduleAuditFailure_RollsBackCreatedExpense()
        {
            var dueDate = new DateTime(2026, 5, 10);
            var template = NewTemplate(ExpenseRecurrenceFrequency.Daily, dueDate, 10);
            _templates.Setup(repository => repository.GetDueForUpdateAsync(dueDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { template });
            _expenses.Setup(repository => repository.TryAddWithUniqueExpenseNoAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Expense expense, CancellationToken _) =>
                {
                    expense.Id = 4;
                    return expense;
                });
            _audit.Setup(audit => audit.LogRequiredAsync(
                    nameof(RecurringExpenseTemplate), It.IsAny<int>(), "Generate", It.IsAny<object?>(), It.IsAny<object?>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("schedule audit unavailable"));

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => CreateService().GenerateDueExpensesAsync(dueDate));

            _expenses.Verify(repository => repository.TryAddWithUniqueExpenseNoAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()), Times.Once);
            _templates.Verify(repository => repository.UpdateAsync(template, It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task AddAsync_UnsupportedFrequency_IsRejectedBeforeOpeningTransaction()
        {
            var template = NewTemplate("Quarterly", new DateTime(2026, 6, 1), 1);

            await Assert.ThrowsAsync<ArgumentException>(() => CreateService().AddAsync(template));

            _unitOfWork.Verify(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task AddAsync_UsesAuthenticatedUserForTemplateCreatorAndAuditActor()
        {
            var actor = new User { Id = 23, Username = "leo", FullName = "Leo Example" };
            _userSession.SetupGet(session => session.CurrentUser).Returns(actor);
            _templates.Setup(repository => repository.AddAsync(It.IsAny<RecurringExpenseTemplate>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((RecurringExpenseTemplate saved, CancellationToken _) =>
                {
                    saved.Id = 88;
                    return saved;
                });
            var template = NewTemplate(ExpenseRecurrenceFrequency.Monthly, new DateTime(2026, 7, 1), 1);
            template.Id = 0;

            var created = await CreateService().AddAsync(template);

            Assert.Equal(actor.Id, created.CreatedByUserId);
            _audit.Verify(audit => audit.LogRequiredAsync(nameof(RecurringExpenseTemplate), 88, "Create",
                null, It.Is<object?>(values => ((RecurringExpenseTemplate)values!).CreatedByUserId == actor.Id),
                actor.Id, actor.FullName, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task UpdateAndDeleteAsync_UseAuthenticatedAuditActorAndPreserveOriginalCreator()
        {
            var actor = new User { Id = 23, Username = "leo", FullName = "Leo Example" };
            _userSession.SetupGet(session => session.CurrentUser).Returns(actor);
            var existing = NewTemplate(ExpenseRecurrenceFrequency.Monthly, new DateTime(2026, 7, 1), 1);
            existing.CreatedByUserId = 5;
            _templates.Setup(repository => repository.GetByIdAsync(existing.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existing);
            var edited = NewTemplate(ExpenseRecurrenceFrequency.Monthly, new DateTime(2026, 7, 1), 1);
            edited.CreatedByUserId = 99;

            var service = CreateService();
            await service.UpdateAsync(edited);
            await service.DeleteAsync(existing.Id);

            Assert.Equal(existing.CreatedByUserId, edited.CreatedByUserId);
            _audit.Verify(audit => audit.LogRequiredAsync(nameof(RecurringExpenseTemplate), existing.Id, "Update",
                It.IsAny<object?>(), It.IsAny<object?>(), actor.Id, actor.FullName, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _audit.Verify(audit => audit.LogRequiredAsync(nameof(RecurringExpenseTemplate), existing.Id, "Delete",
                It.IsAny<object?>(), null, actor.Id, actor.FullName, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Theory]
        [InlineData(2024, 2, 29, 2025, 2, 28)]
        [InlineData(2025, 2, 28, 2026, 2, 28)]
        public void GetNextDueDate_Yearly_UsesOriginalLeapDayAnchor(
            int currentYear, int currentMonth, int currentDay,
            int expectedYear, int expectedMonth, int expectedDay)
        {
            var template = NewTemplate(ExpenseRecurrenceFrequency.Yearly, new DateTime(2024, 2, 29), 29);
            template.StartDate = new DateTime(2024, 2, 29);

            var nextDate = ExpenseRecurrenceSchedule.GetNextDueDate(template, new DateTime(currentYear, currentMonth, currentDay));

            Assert.Equal(new DateTime(expectedYear, expectedMonth, expectedDay), nextDate);
        }

        [Theory]
        [InlineData(1000, false)]
        [InlineData(1001, true)]
        public async Task GenerateDueExpensesAsync_BoundsBatchAndReportsWhetherMoreDueDatesRemain(int totalDueOccurrences, bool expectedHasMoreDue)
        {
            var startDate = new DateTime(2020, 1, 1);
            var throughDate = startDate.AddDays(totalDueOccurrences - 1);
            var template = NewTemplate(ExpenseRecurrenceFrequency.Daily, startDate, startDate.Day);
            template.StartDate = startDate;
            _templates.Setup(repository => repository.GetDueForUpdateAsync(throughDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => template.NextDueDate.Date <= throughDate.Date
                    ? new[] { template }
                    : Array.Empty<RecurringExpenseTemplate>());
            var createdExpenses = new List<Expense>();
            _expenses.Setup(repository => repository.TryAddWithUniqueExpenseNoAsync(It.IsAny<Expense>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Expense expense, CancellationToken _) =>
                {
                    expense.Id = createdExpenses.Count + 1;
                    createdExpenses.Add(expense);
                    return expense;
                });
            var service = CreateService();

            var firstBatch = await service.GenerateDueExpensesAsync(throughDate);

            Assert.Equal(1000, firstBatch.GeneratedExpenses.Count);
            Assert.Equal(expectedHasMoreDue, firstBatch.HasMoreDue);
            Assert.Equal(startDate.AddDays(1000), template.NextDueDate);

            var secondBatch = await service.GenerateDueExpensesAsync(throughDate);

            Assert.Equal(expectedHasMoreDue ? 1 : 0, secondBatch.GeneratedExpenses.Count);
            Assert.False(secondBatch.HasMoreDue);
            Assert.Equal(totalDueOccurrences, createdExpenses.Count);
            Assert.Equal(totalDueOccurrences, createdExpenses.Select(expense => expense.RecurrenceDate).Distinct().Count());
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
            _unitOfWork.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        private RecurringExpenseService CreateService()
            => new(_templates.Object, _expenses.Object, _unitOfWork.Object, _audit.Object, _userSession.Object);

        private static RecurringExpenseTemplate NewTemplate(string frequency, DateTime nextDueDate, int dayOfMonth)
        {
            return new RecurringExpenseTemplate
            {
                Id = 42,
                TemplateName = "Shop rent",
                ExpenseTypeId = 2,
                Amount = 500000m,
                PaymentMethod = "Cash",
                Frequency = frequency,
                StartDate = new DateTime(2026, 1, 1),
                NextDueDate = nextDueDate,
                DayOfMonth = dayOfMonth,
                IsActive = true
            };
        }
    }
}
