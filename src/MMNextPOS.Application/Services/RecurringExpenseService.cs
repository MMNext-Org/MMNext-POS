using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public sealed class RecurringExpenseService : IRecurringExpenseService
    {
        private const int MaxOccurrencesPerRun = 1000;
        private readonly IRecurringExpenseRepository _templates;
        private readonly IExpenseRepository _expenses;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IAuditService _auditService;
        private readonly IUserSession _userSession;

        public RecurringExpenseService(
            IRecurringExpenseRepository templates,
            IExpenseRepository expenses,
            IUnitOfWork unitOfWork,
            IAuditService auditService,
            IUserSession userSession)
        {
            _templates = templates ?? throw new ArgumentNullException(nameof(templates));
            _expenses = expenses ?? throw new ArgumentNullException(nameof(expenses));
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
        }

        public Task<RecurringExpenseTemplate?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
            => _templates.GetByIdAsync(id, cancellationToken);

        public Task<IReadOnlyList<RecurringExpenseTemplate>> GetAllAsync(CancellationToken cancellationToken = default)
            => _templates.GetAllAsync(cancellationToken);

        public async Task<RecurringExpenseTemplate> AddAsync(RecurringExpenseTemplate template, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(template);
            NormalizeAndValidate(template, isNew: true);
            var actor = GetAuditActor();
            template.CreatedByUserId = actor.UserId;
            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var created = await _templates.AddAsync(template, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(nameof(RecurringExpenseTemplate), created.Id, "Create", null, created,
                    actor.UserId, actor.UserName, $"Created recurring expense template {created.TemplateName}", cancellationToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return created;
            }
            catch (Exception failure)
            {
                await TryRollbackAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        public async Task UpdateAsync(RecurringExpenseTemplate template, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(template);
            if (template.Id <= 0)
                throw new ArgumentOutOfRangeException(nameof(template), "A saved recurring expense template is required.");
            NormalizeAndValidate(template, isNew: false);
            var actor = GetAuditActor();
            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var existing = await _templates.GetByIdAsync(template.Id, cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidOperationException($"Recurring expense template {template.Id} was not found.");
                template.CreatedByUserId = existing.CreatedByUserId;
                await _templates.UpdateAsync(template, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(nameof(RecurringExpenseTemplate), template.Id, "Update", existing, template,
                    actor.UserId, actor.UserName, $"Updated recurring expense template {template.TemplateName}", cancellationToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                await TryRollbackAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            if (id <= 0)
                throw new ArgumentOutOfRangeException(nameof(id));
            var actor = GetAuditActor();
            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var existing = await _templates.GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidOperationException($"Recurring expense template {id} was not found.");
                await _templates.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(nameof(RecurringExpenseTemplate), id, "Delete", existing, null,
                    actor.UserId, actor.UserName, $"Deleted recurring expense template {existing.TemplateName}", cancellationToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                await TryRollbackAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        public async Task<RecurringExpenseGenerationResult> GenerateDueExpensesAsync(DateTime throughDate, CancellationToken cancellationToken = default)
        {
            var cutoff = throughDate.Date;
            var generated = new List<Expense>();
            var actor = GetAuditActor();
            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var dueTemplates = await _templates.GetDueForUpdateAsync(cutoff, cancellationToken).ConfigureAwait(false);
                foreach (var template in dueTemplates)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var oldNextDueDate = template.NextDueDate.Date;
                    var oldIsActive = template.IsActive;
                    if (template.EndDate.HasValue && template.NextDueDate.Date > template.EndDate.Value.Date)
                    {
                        template.IsActive = false;
                        await _templates.UpdateAsync(template, cancellationToken).ConfigureAwait(false);
                        await _auditService.LogRequiredAsync(nameof(RecurringExpenseTemplate), template.Id, "Generate",
                            new { NextDueDate = oldNextDueDate, IsActive = oldIsActive },
                            new { template.NextDueDate, template.IsActive },
                            actor.UserId, actor.UserName, $"Deactivated expired recurring expense template {template.TemplateName}", cancellationToken).ConfigureAwait(false);
                        continue;
                    }

                    while (template.NextDueDate.Date <= cutoff
                        && (!template.EndDate.HasValue || template.NextDueDate.Date <= template.EndDate.Value.Date))
                    {
                        if (generated.Count >= MaxOccurrencesPerRun)
                            break;

                        var occurrenceDate = template.NextDueDate.Date;
                        var expense = CreateOccurrence(template, occurrenceDate, actor.UserId);
                        var created = await AddOccurrenceWithAvailableExpenseNoAsync(expense, cancellationToken).ConfigureAwait(false);
                        generated.Add(created);
                        await _auditService.LogRequiredAsync(nameof(Expense), created.Id, "Create", null, created,
                            actor.UserId, actor.UserName, $"Generated from recurring expense template {template.Id} for {occurrenceDate:yyyy-MM-dd}", cancellationToken).ConfigureAwait(false);

                        template.NextDueDate = ExpenseRecurrenceSchedule.GetNextDueDate(template, occurrenceDate);
                        if (template.EndDate.HasValue && template.NextDueDate.Date > template.EndDate.Value.Date)
                            template.IsActive = false;
                    }

                    if (template.NextDueDate.Date != oldNextDueDate || template.IsActive != oldIsActive)
                    {
                        await _templates.UpdateAsync(template, cancellationToken).ConfigureAwait(false);
                        await _auditService.LogRequiredAsync(nameof(RecurringExpenseTemplate), template.Id, "Generate",
                            new { NextDueDate = oldNextDueDate, IsActive = oldIsActive },
                            new { template.NextDueDate, template.IsActive },
                            actor.UserId, actor.UserName, $"Advanced recurring expense schedule {template.TemplateName}", cancellationToken).ConfigureAwait(false);
                    }
                }

                var hasMoreDue = dueTemplates.Any(template => template.IsActive
                    && template.NextDueDate.Date <= cutoff
                    && (!template.EndDate.HasValue || template.NextDueDate.Date <= template.EndDate.Value.Date));
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return new RecurringExpenseGenerationResult(generated, hasMoreDue);
            }
            catch (Exception failure)
            {
                await TryRollbackAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        private async Task<Expense> AddOccurrenceWithAvailableExpenseNoAsync(Expense expense, CancellationToken cancellationToken)
        {
            var proposedExpenseNo = expense.ExpenseNo;
            for (long suffix = 1; ; suffix++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var candidate = suffix == 1 ? proposedExpenseNo : $"{proposedExpenseNo}-{suffix}";
                if (await _expenses.ExpenseNoExistsAsync(candidate, cancellationToken).ConfigureAwait(false))
                    continue;

                expense.ExpenseNo = candidate;
                var created = await _expenses.TryAddWithUniqueExpenseNoAsync(expense, cancellationToken).ConfigureAwait(false);
                if (created != null)
                    return created;
            }
        }

        private static Expense CreateOccurrence(RecurringExpenseTemplate template, DateTime occurrenceDate, int? createdByUserId)
        {
            return new Expense
            {
                ExpenseNo = $"RE-{template.Id:D6}-{occurrenceDate:yyyyMMdd}",
                ExpenseTypeId = template.ExpenseTypeId,
                ExpenseDate = occurrenceDate,
                Amount = template.Amount,
                PaymentMethod = template.PaymentMethod,
                ReferenceNo = null,
                LocationId = template.LocationId,
                VendorId = template.VendorId,
                Description = template.Description ?? template.TemplateName,
                Notes = template.Notes,
                Status = "Active",
                CreatedByUserId = createdByUserId,
                RecurringExpenseTemplateId = template.Id,
                RecurrenceDate = occurrenceDate
            };
        }

        private (int? UserId, string UserName) GetAuditActor()
        {
            var user = _userSession.CurrentUser;
            int? userId = user is { Id: > 0 } ? user.Id : null;
            var userName = user?.FullName;
            if (string.IsNullOrWhiteSpace(userName))
                userName = user?.Username;
            if (string.IsNullOrWhiteSpace(userName))
                userName = "System";
            return (userId, userName);
        }

        private static void NormalizeAndValidate(RecurringExpenseTemplate template, bool isNew)
        {
            template.TemplateName = template.TemplateName?.Trim() ?? string.Empty;
            template.Frequency = template.Frequency?.Trim() ?? string.Empty;
            template.PaymentMethod = template.PaymentMethod?.Trim() ?? string.Empty;
            template.StartDate = template.StartDate.Date;
            template.NextDueDate = isNew ? template.StartDate : template.NextDueDate.Date;
            if (isNew)
                template.DayOfMonth = template.StartDate.Day;
            template.EndDate = template.EndDate?.Date;
            template.Description = string.IsNullOrWhiteSpace(template.Description) ? null : template.Description.Trim();
            template.Notes = string.IsNullOrWhiteSpace(template.Notes) ? null : template.Notes.Trim();

            if (template.TemplateName.Length is < 1 or > 100)
                throw new ArgumentException("Template name must contain between 1 and 100 characters.", nameof(template));
            if (template.ExpenseTypeId <= 0)
                throw new ArgumentOutOfRangeException(nameof(template), "A valid expense type is required.");
            if (template.Amount <= 0m)
                throw new ArgumentOutOfRangeException(nameof(template), "Recurring expense amount must be greater than zero.");
            if (template.PaymentMethod.Length is < 1 or > 50)
                throw new ArgumentException("A payment method of 1 to 50 characters is required.", nameof(template));
            if (!ExpenseRecurrenceSchedule.IsSupportedFrequency(template.Frequency))
                throw new ArgumentException("Choose Daily, Weekly, Monthly, or Yearly recurrence.", nameof(template));
            if (template.DayOfMonth is < 1 or > 31)
                throw new ArgumentOutOfRangeException(nameof(template), "Day of month must be between 1 and 31.");
            if (template.NextDueDate.Date < template.StartDate.Date)
                throw new ArgumentException("Next due date cannot be earlier than the schedule start date.", nameof(template));
            if (template.EndDate.HasValue && template.EndDate.Value.Date < template.StartDate.Date)
                throw new ArgumentException("End date cannot be earlier than the schedule start date.", nameof(template));
        }

        private async Task TryRollbackAsync(Exception originalFailure)
        {
            try
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception rollbackFailure)
            {
                originalFailure.Data["RollbackFailure"] = rollbackFailure;
            }
        }
    }
}
