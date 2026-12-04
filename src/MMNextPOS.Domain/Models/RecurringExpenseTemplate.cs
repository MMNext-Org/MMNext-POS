using System;

namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// A reusable schedule that creates ordinary expense transactions on due dates.
    /// Generated transactions remain independent and can be reviewed or voided normally.
    /// </summary>
    public sealed class RecurringExpenseTemplate : EntityBase
    {
        public string TemplateName { get; set; } = string.Empty;
        public int ExpenseTypeId { get; set; }
        public decimal Amount { get; set; }
        public string PaymentMethod { get; set; } = "Cash";
        public string Frequency { get; set; } = ExpenseRecurrenceFrequency.Monthly;
        public DateTime StartDate { get; set; } = DateTime.Today;
        public DateTime NextDueDate { get; set; } = DateTime.Today;
        public DateTime? EndDate { get; set; }
        public int DayOfMonth { get; set; } = DateTime.Today.Day;
        public int? LocationId { get; set; }
        public int? VendorId { get; set; }
        public string? Description { get; set; }
        public string? Notes { get; set; }
        public bool IsActive { get; set; } = true;
        public int? CreatedByUserId { get; set; }
    }

    public static class ExpenseRecurrenceFrequency
    {
        public const string Daily = "Daily";
        public const string Weekly = "Weekly";
        public const string Monthly = "Monthly";
        public const string Yearly = "Yearly";
    }
}
