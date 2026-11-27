using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// List page for Starman sale price transfer/accept records. Exposes Accept and
    /// Reject toolbar actions that move a Pending transfer to a terminal state.
    /// </summary>
    public partial class StarSalePriceTransfersListPage : ListPage<StarSalePriceTransfer, IStarSalePriceTransferService>
    {
        private readonly IUserSession _userSession;

        public StarSalePriceTransfersListPage(
            IStarSalePriceTransferService service,
            IUserSession userSession,
            IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
        }

        protected override string GetPageTitle() => "Sale Price Transfers";

        protected override void ConfigureColumns(GridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new GridColumn { FieldName = "Id", Caption = "ID", Width = 60, Visible = true },
                new GridColumn { FieldName = "TransferNo", Caption = "Transfer No", Width = 160, Visible = true },
                new GridColumn { FieldName = "FromLocationId", Caption = "From", Width = 100, Visible = true },
                new GridColumn { FieldName = "ToLocationId", Caption = "To", Width = 100, Visible = true },
                new GridColumn { FieldName = "TransferDate", Caption = "Transfer Date", Width = 140, Visible = true },
                new GridColumn { FieldName = "AcceptedDate", Caption = "Accepted Date", Width = 140, Visible = true },
                new GridColumn { FieldName = "Status", Caption = "Status", Width = 100, Visible = true },
                new GridColumn { FieldName = "Notes", Caption = "Notes", Width = 200, Visible = true }
            });
        }

        protected override async Task<IEnumerable<StarSalePriceTransfer>> GetItemsAsync(CancellationToken cancellationToken)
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
                var selected = _gridView.GetRow(_gridView.FocusedRowHandle) as StarSalePriceTransfer;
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
                    selected.AcceptedDate = DateTime.UtcNow;
                selected.AcceptedByUserId = _userSession.CurrentUser?.Id;

                await _service.UpdateAsync(selected, ct);
                await LoadAsync(ct);
            });
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<StarSalePriceTransferEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new StarSalePriceTransfer();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(StarSalePriceTransfer entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<StarSalePriceTransferEditForm>();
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
