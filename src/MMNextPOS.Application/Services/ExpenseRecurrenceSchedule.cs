using System;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    public static class ExpenseRecurrenceSchedule
    {
        public static DateTime GetNextDueDate(RecurringExpenseTemplate template, DateTime occurrenceDate)
        {
            ArgumentNullException.ThrowIfNull(template);
            var current = occurrenceDate.Date;

            if (string.Equals(template.Frequency, ExpenseRecurrenceFrequency.Daily, StringComparison.OrdinalIgnoreCase))
                return current.AddDays(1);
            if (string.Equals(template.Frequency, ExpenseRecurrenceFrequency.Weekly, StringComparison.OrdinalIgnoreCase))
                return current.AddDays(7);
            if (string.Equals(template.Frequency, ExpenseRecurrenceFrequency.Monthly, StringComparison.OrdinalIgnoreCase))
            {
                var nextMonth = new DateTime(current.Year, current.Month, 1).AddMonths(1);
                var day = Math.Clamp(template.DayOfMonth, 1, DateTime.DaysInMonth(nextMonth.Year, nextMonth.Month));
                return new DateTime(nextMonth.Year, nextMonth.Month, day);
            }
            if (string.Equals(template.Frequency, ExpenseRecurrenceFrequency.Yearly, StringComparison.OrdinalIgnoreCase))
            {
                var nextYear = current.Year + 1;
                var month = template.StartDate.Month;
                var day = Math.Clamp(template.StartDate.Day, 1, DateTime.DaysInMonth(nextYear, month));
                return new DateTime(nextYear, month, day);
            }

            throw new ArgumentException($"Unsupported recurring-expense frequency '{template.Frequency}'.", nameof(template));
        }

        public static bool IsSupportedFrequency(string? frequency)
        {
            return string.Equals(frequency, ExpenseRecurrenceFrequency.Daily, StringComparison.OrdinalIgnoreCase)
                || string.Equals(frequency, ExpenseRecurrenceFrequency.Weekly, StringComparison.OrdinalIgnoreCase)
                || string.Equals(frequency, ExpenseRecurrenceFrequency.Monthly, StringComparison.OrdinalIgnoreCase)
                || string.Equals(frequency, ExpenseRecurrenceFrequency.Yearly, StringComparison.OrdinalIgnoreCase);
        }
    }
}
