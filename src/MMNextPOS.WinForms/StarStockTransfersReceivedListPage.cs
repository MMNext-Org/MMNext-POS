using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// List page for Starman stock transfer received/accept records. Exposes Accept and
    /// Reject toolbar actions that move a Pending transfer to a terminal state.
    /// </summary>
    public partial class StarStockTransfersReceivedListPage : ListPage<StarStockTransferReceived, IStarStockTransferReceivedService>
    {
        private readonly IUserSession _userSession;

        public StarStockTransfersReceivedListPage(
            IStarStockTransferReceivedService service,
            IUserSession userSession,
            IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
        }

        protected override string GetPageTitle() => "Stock Transfers (Received)";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "TransferNo", HeaderText = "Transfer No", Width = 160, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "FromLocationId", HeaderText = "From", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ToLocationId", HeaderText = "To", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "TransferDate", HeaderText = "Transfer Date", Width = 140, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ReceivedDate", HeaderText = "Received Date", Width = 140, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Status", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Notes", HeaderText = "Notes", Width = 200, Visible = true }
            });
        }

        protected override async Task<IEnumerable<StarStockTransferReceived>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        /// <summary>
        /// Adds Accept / Reject buttons to the toolbar after the standard CRUD buttons.
        /// </summary>
        public void AddWorkflowButtons()
        {
            AppendToolbarButton("Accept", async (s, e) => await TransitionAsync("Accepted"));
            AppendToolbarButton("Reject", async (s, e) => await TransitionAsync("Rejected"));
        }

        private async Task TransitionAsync(string newStatus)
        {
            await RunAsync(async ct =>
            {
                var selected = SelectedEntity;
                if (selected == null)
                {
                    ShowInfo("Select a transfer first.");
                    return;
                }

                if (!string.Equals(selected.Status, "Pending", StringComparison.OrdinalIgnoreCase))
                {
                    ShowInfo($"Transfer {selected.TransferNo} is already {selected.Status}.");
                    return;
                }

                if (!ShowConfirm($"{newStatus} transfer {selected.TransferNo}?"))
                    return;

                selected.Status = newStatus;
                if (newStatus == "Accepted")
                    selected.ReceivedDate = DateTime.UtcNow;
                selected.ReceivedByUserId = _userSession.CurrentUser?.Id;

                await _service.UpdateAsync(selected, ct);
                await LoadAsync(ct);
            });
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<StarStockTransferReceivedEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new StarStockTransferReceived();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(StarStockTransferReceived entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<StarStockTransferReceivedEditForm>();
            dialog.LoadEntityData(entity);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                dialog.SaveEntityData(entity);
                await _service.UpdateAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteAsync(id, cancellationToken);
        }
    }
}
