using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public sealed class RecurringExpensesListPage : ListPage<RecurringExpenseTemplate, IRecurringExpenseService>
    {
        public RecurringExpensesListPage(IRecurringExpenseService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            AppendToolbarButton("Generate Due", async (_, _) => await GenerateDueAsync(), 910, 110);
        }

        protected override string GetPageTitle() => "Recurring Expenses";

        protected override void ConfigureColumns(GridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new GridColumn { FieldName = nameof(RecurringExpenseTemplate.Id), Caption = "ID", Width = 55, Visible = true },
                new GridColumn { FieldName = nameof(RecurringExpenseTemplate.TemplateName), Caption = "Schedule", Width = 170, Visible = true },
                new GridColumn { FieldName = nameof(RecurringExpenseTemplate.ExpenseTypeId), Caption = "Expense Type ID", Width = 100, Visible = true },
                new GridColumn { FieldName = nameof(RecurringExpenseTemplate.Amount), Caption = "Amount", Width = 120, Visible = true, DisplayFormat = { FormatString = "n2", FormatType = DevExpress.Utils.FormatType.Numeric } },
                new GridColumn { FieldName = nameof(RecurringExpenseTemplate.PaymentMethod), Caption = "Method", Width = 100, Visible = true },
                new GridColumn { FieldName = nameof(RecurringExpenseTemplate.Frequency), Caption = "Frequency", Width = 100, Visible = true },
                new GridColumn { FieldName = nameof(RecurringExpenseTemplate.NextDueDate), Caption = "Next Due", Width = 120, Visible = true, DisplayFormat = { FormatString = "d", FormatType = DevExpress.Utils.FormatType.DateTime } },
                new GridColumn { FieldName = nameof(RecurringExpenseTemplate.EndDate), Caption = "End Date", Width = 120, Visible = true, DisplayFormat = { FormatString = "d", FormatType = DevExpress.Utils.FormatType.DateTime } },
                new GridColumn { FieldName = nameof(RecurringExpenseTemplate.IsActive), Caption = "Active", Width = 65, Visible = true }
            });
        }

        protected override async Task<IEnumerable<RecurringExpenseTemplate>> GetItemsAsync(CancellationToken cancellationToken)
            => await _service.GetAllAsync(cancellationToken).ConfigureAwait(false);

        protected override async Task OnNewAsync()
        {
            var template = new RecurringExpenseTemplate();
            using var dialog = _serviceProvider.GetRequiredService<RecurringExpenseTemplateEditForm>();
            await dialog.PrepareAsync(template, CancellationToken);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            dialog.SaveEntityData(template);
            await _service.AddAsync(template, CancellationToken);
            await LoadAsync(CancellationToken);
        }

        protected override async Task OnEditAsync(RecurringExpenseTemplate template)
        {
            using var dialog = _serviceProvider.GetRequiredService<RecurringExpenseTemplateEditForm>();
            await dialog.PrepareAsync(template, CancellationToken);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            dialog.SaveEntityData(template);
            await _service.UpdateAsync(template, CancellationToken);
            await LoadAsync(CancellationToken);
        }

        protected override Task DeleteAsync(int id, CancellationToken cancellationToken)
            => _service.DeleteAsync(id, cancellationToken);

        private async Task GenerateDueAsync()
        {
            try
            {
                var result = await _service.GenerateDueExpensesAsync(DateTime.Today, CancellationToken);
                ShowInfo(result.HasMoreDue
                    ? $"Generated {result.GeneratedExpenses.Count} expense transaction(s). The 1,000-occurrence batch limit was reached and more dates remain due. Select Generate Due again to process the next batch; already-generated dates will not be repeated."
                    : result.GeneratedExpenses.Count == 0
                    ? "No recurring expenses are due through today."
                    : $"Generated {result.GeneratedExpenses.Count} expense transaction(s). Review them in Expenses.");
                await LoadAsync(CancellationToken);
            }
            catch (OperationCanceledException)
            {
                ShowInfo("Recurring-expense generation was cancelled; no partial batch was committed.");
            }
            catch (Exception exception)
            {
                ShowError($"Recurring expenses were not generated: {exception.Message}");
            }
        }
    }
}
