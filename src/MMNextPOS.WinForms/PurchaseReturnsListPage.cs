using System;
using System.Collections.Generic;
using System.Linq;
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
    /// <summary>List and lifecycle actions for purchase returns.</summary>
    public sealed class PurchaseReturnsListPage : ListPage<PurchaseReturn, IPurchaseReturnService>
    {
        private readonly IUserSession _userSession;
        private readonly SimpleButton _receiveButton;
        private readonly SimpleButton _cancelReturnButton;

        public PurchaseReturnsListPage(IPurchaseReturnService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            _userSession = serviceProvider.GetRequiredService<IUserSession>();
            SetStatusFilterOptions(PurchaseReturnListFilters.StatusOptions);
            _receiveButton = AppendToolbarButton("Receive", async (_, _) => await OpenReceiveDialogAsync(), 910, 90);
            _cancelReturnButton = AppendToolbarButton("Cancel Return", async (_, _) => await CancelSelectedReturnAsync(), 1005, 120);
            UpdateLifecycleActionStates();
        }

        protected override string GetPageTitle() => "Purchase Returns";

        protected override void ConfigureColumns(GridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new GridColumn { FieldName = nameof(PurchaseReturn.Id), Caption = "ID", Width = 60, Visible = true },
                new GridColumn { FieldName = nameof(PurchaseReturn.ReturnNo), Caption = "Return #", Width = 140, Visible = true },
                new GridColumn { FieldName = nameof(PurchaseReturn.PurchaseId), Caption = "Source Purchase ID", Width = 130, Visible = true },
                new GridColumn { FieldName = nameof(PurchaseReturn.SupplierId), Caption = "Supplier ID", Width = 100, Visible = true },
                new GridColumn { FieldName = nameof(PurchaseReturn.ReturnDate), Caption = "Date", Width = 120, Visible = true, DisplayFormat = { FormatString = "g", FormatType = DevExpress.Utils.FormatType.DateTime } },
                new GridColumn { FieldName = nameof(PurchaseReturn.TotalAmount), Caption = "Estimated Cost", Width = 130, Visible = true, DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric } },
                new GridColumn { FieldName = nameof(PurchaseReturn.Reason), Caption = "Reason", Width = 200, Visible = true },
                new GridColumn { FieldName = nameof(PurchaseReturn.Status), Caption = "Status", Width = 130, Visible = true },
                new GridColumn { FieldName = nameof(PurchaseReturn.Notes), Caption = "Notes", Width = 200, Visible = true }
            });
        }

        protected override async Task<IEnumerable<PurchaseReturn>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override IQueryable<PurchaseReturn> ApplySearchFilter(IQueryable<PurchaseReturn> query, string searchText)
        {
            return PurchaseReturnListFilters.ApplySearch(query, searchText);
        }

        protected override IQueryable<PurchaseReturn> ApplyDateFromFilter(IQueryable<PurchaseReturn> query, DateTime dateFrom)
        {
            return PurchaseReturnListFilters.ApplyDateFrom(query, dateFrom);
        }

        protected override IQueryable<PurchaseReturn> ApplyDateToFilter(IQueryable<PurchaseReturn> query, DateTime dateTo)
        {
            return PurchaseReturnListFilters.ApplyDateTo(query, dateTo);
        }

        protected override IQueryable<PurchaseReturn> ApplyStatusFilter(IQueryable<PurchaseReturn> query, string status)
        {
            return PurchaseReturnListFilters.ApplyStatus(query, status);
        }

        protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
        {
            await base.LoadCoreAsync(cancellationToken);
            UpdateLifecycleActionStates();
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<PurchaseReturnEditForm>();
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            var purchaseReturn = new PurchaseReturn();
            dialog.SaveEntityData(purchaseReturn);
            var details = dialog.GetReturnDetails();
            await RunAsync(async token =>
            {
                await _service.CreatePurchaseReturnAsync(purchaseReturn, details, token);
                await LoadAsync(token);
            });
        }

        protected override async Task OnEditAsync(PurchaseReturn entity)
        {
            PurchaseReturn? purchaseReturn = null;
            var readCompleted = false;
            await RunAsync(async token =>
            {
                purchaseReturn = await _service.GetByIdAsync(entity.Id, token);
                readCompleted = true;
            });
            if (purchaseReturn == null)
            {
                if (readCompleted)
                {
                    ShowInfo("This purchase return no longer exists. Refresh the list and try again.");
                    await LoadAsync(CancellationToken);
                }
                return;
            }

            using var dialog = _serviceProvider.GetRequiredService<PurchaseReturnEditForm>();
            dialog.LoadEntityData(purchaseReturn);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            dialog.SaveEntityData(purchaseReturn);
            var details = dialog.GetReturnDetails();
            await RunAsync(async token =>
            {
                await _service.UpdatePurchaseReturnAsync(purchaseReturn, details, token);
                await LoadAsync(token);
            });
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteAsync(id, cancellationToken);
        }

        protected override void OnFocusedRowChanged(object sender, DevExpress.XtraGrid.Views.Base.FocusedRowChangedEventArgs e)
        {
            base.OnFocusedRowChanged(sender, e);
            UpdateLifecycleActionStates();
        }

        private async Task OpenReceiveDialogAsync()
        {
            if (!CanManageReturns())
            {
                ShowError("Only the existing Admin or Manager purchase-return page roles can receive returned goods.");
                return;
            }

            var selected = GetSelectedReturn();
            if (selected == null)
            {
                ShowInfo("Select a purchase return first.");
                return;
            }
            if (!IsReceivableStatus(selected.Status))
            {
                ShowInfo("Only Active or PartiallyReceived purchase returns can be received.");
                return;
            }

            PurchaseReturn? purchaseReturn = null;
            var readCompleted = false;
            await RunAsync(async token =>
            {
                purchaseReturn = await _service.GetByIdAsync(selected.Id, token);
                readCompleted = true;
            });
            if (purchaseReturn == null)
            {
                if (readCompleted)
                {
                    ShowInfo("This purchase return no longer exists. Refresh the list and try again.");
                    await LoadAsync(CancellationToken);
                }
                return;
            }

            using var dialog = _serviceProvider.GetRequiredService<PurchaseReturnEditForm>();
            dialog.OpenForReceipt(purchaseReturn);
            dialog.ShowDialog(this);
            if (dialog.Updated)
            {
                await LoadAsync(CancellationToken);
            }
        }

        private async Task CancelSelectedReturnAsync()
        {
            if (!CanManageReturns())
            {
                ShowError("Only the existing Admin or Manager purchase-return page roles can cancel a return.");
                return;
            }

            var purchaseReturn = GetSelectedReturn();
            if (purchaseReturn == null)
            {
                ShowInfo("Select a purchase return first.");
                return;
            }
            if (!IsCancellableStatus(purchaseReturn.Status))
            {
                ShowInfo("Only an Active purchase return with no posted receipt can be cancelled.");
                return;
            }
            if (!ShowConfirm($"Cancel purchase return '{purchaseReturn.ReturnNo}'?", "Confirm Cancellation")) return;

            await RunAsync(async cancellationToken =>
            {
                await _service.CancelPurchaseReturnAsync(purchaseReturn.Id, cancellationToken);
                await LoadAsync(cancellationToken);
            });
        }

        private void UpdateLifecycleActionStates()
        {
            var selected = GetSelectedReturn();
            var canManage = CanManageReturns();
            var receivable = selected != null && IsReceivableStatus(selected.Status);
            var cancellable = selected != null && IsCancellableStatus(selected.Status);
            _receiveButton.Enabled = canManage && receivable;
            _cancelReturnButton.Enabled = canManage && cancellable;
        }

        private bool CanManageReturns()
        {
            return _userSession.IsAuthenticated
                && (_userSession.HasRole("Admin") || _userSession.HasRole("Manager"));
        }

        private PurchaseReturn? GetSelectedReturn()
        {
            return _gridView.FocusedRowHandle >= 0
                ? _gridView.GetRow(_gridView.FocusedRowHandle) as PurchaseReturn
                : null;
        }

        private static bool IsReceivableStatus(string? status)
        {
            return string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase)
                || string.Equals(status, "PartiallyReceived", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsCancellableStatus(string? status)
        {
            return string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase);
        }
    }
}
