using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// List page for sale price change history (audit register).
    /// Price changes are recorded by the product workflow; this page is the read view.
    /// </summary>
    public partial class SalePriceHistoryListPage : ListPage<SalePriceHistory, ISalePriceHistoryService>
    {
        public SalePriceHistoryListPage(ISalePriceHistoryService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Sale Price History";

        // Audit register: history rows must not be deletable from the UI.
        protected override bool ShowDeleteButton => false;

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ProductId", HeaderText = "Product ID", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "OldPrice", HeaderText = "Old Price", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "NewPrice", HeaderText = "New Price", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "EffectiveDate", HeaderText = "Effective Date", Width = 140, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ChangedByUserId", HeaderText = "Changed By", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Reason", HeaderText = "Reason", Width = 240, Visible = true }
            });
        }

        protected override async Task<IEnumerable<SalePriceHistory>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override Task OnNewAsync()
        {
            ShowInfo("Price changes are recorded from the product edit screen.");
            return Task.CompletedTask;
        }

        protected override Task OnEditAsync(SalePriceHistory entity)
        {
            ShowInfo("Price history is an audit register and cannot be edited.");
            return Task.CompletedTask;
        }

        protected override Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            // Unreachable (Delete button hidden); keep the register intact
            // even if a future caller wires delete up again.
            ShowInfo("Price history is an audit register and cannot be deleted.");
            return Task.CompletedTask;
        }
    }
}
