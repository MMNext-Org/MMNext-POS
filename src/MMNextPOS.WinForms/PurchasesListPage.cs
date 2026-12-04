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
    /// <summary>
    /// List page for purchase orders and goods receiving.
    /// The page itself is currently visible only to Admin and Manager roles in MainForm.
    /// </summary>
    public partial class PurchasesListPage : ListPage<Purchase, IPurchaseService>
    {
        private readonly IUserSession _userSession;
        private readonly IProductService _productService;
        private SimpleButton _receiveButton = null!;
        private SimpleButton _holdButton = null!;
        private SimpleButton _releaseButton = null!;
        private SimpleButton _cancelButton = null!;

        public PurchasesListPage(IPurchaseService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            _userSession = serviceProvider.GetRequiredService<IUserSession>();
            _productService = serviceProvider.GetRequiredService<IProductService>();
            _receiveButton = AppendToolbarButton("Receive", async (_, _) => await OpenReceiveDialogAsync(), 910, 75);
            _holdButton = AppendToolbarButton("Hold", async (_, _) => await ChangePurchaseStatusAsync("Hold"), 990, 55);
            _releaseButton = AppendToolbarButton("Release", async (_, _) => await ChangePurchaseStatusAsync("Release"), 1050, 65);
            _cancelButton = AppendToolbarButton("Cancel", async (_, _) => await ChangePurchaseStatusAsync("Cancel"), 1120, 65);
            UpdateLifecycleActionStates();
        }

        protected override string GetPageTitle() => "Purchases";

        protected override void ConfigureColumns(GridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new GridColumn { FieldName = "Id", Caption = "ID", Width = 60, Visible = true },
                new GridColumn { FieldName = "InvoiceNo", Caption = "PO #", Width = 150, Visible = true },
                new GridColumn { FieldName = "SupplierId", Caption = "Supplier", Width = 100, Visible = true },
                new GridColumn { FieldName = "PurchaseDate", Caption = "Date", Width = 120, Visible = true, DisplayFormat = { FormatString = "g", FormatType = DevExpress.Utils.FormatType.DateTime } },
                new GridColumn { FieldName = "TotalAmount", Caption = "Total", Width = 120, Visible = true, DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric } },
                new GridColumn { FieldName = "DiscountAmount", Caption = "Discount", Width = 100, Visible = true, DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric } },
                new GridColumn { FieldName = "TaxAmount", Caption = "Tax", Width = 100, Visible = true, DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric } },
                new GridColumn { FieldName = "NetAmount", Caption = "Net", Width = 120, Visible = true, DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric } },
                new GridColumn { FieldName = "PaidAmount", Caption = "Paid", Width = 100, Visible = true, DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric } },
                new GridColumn { FieldName = "Status", Caption = "Status", Width = 130, Visible = true },
                new GridColumn { FieldName = "Notes", Caption = "Notes", Width = 200, Visible = true }
            });
        }

        protected override async Task<IEnumerable<Purchase>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
        {
            await base.LoadCoreAsync(cancellationToken);
            UpdateLifecycleActionStates();
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<PurchaseEditForm>();
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            var entity = new Purchase();
            dialog.SaveEntityData(entity);
            var details = dialog.GetPurchaseDetails();
            await RunAsync(async cancellationToken =>
            {
                await _service.CreatePurchaseWithDetailsAsync(entity, details, cancellationToken);
                await LoadAsync(cancellationToken);
            });
        }

        protected override async Task OnEditAsync(Purchase entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<PurchaseEditForm>();
            dialog.LoadEntityData(entity);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            dialog.SaveEntityData(entity);
            var details = dialog.GetPurchaseDetails();
            await RunAsync(async cancellationToken =>
            {
                if (dialog.LinesChanged)
                {
                    await _service.UpdatePurchaseWithDetailsAsync(entity, details, cancellationToken);
                }
                else
                {
                    await _service.UpdateAsync(entity, cancellationToken);
                }
                await LoadAsync(cancellationToken);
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
            if (!CanManagePurchases())
            {
                ShowError("Only the existing Admin or Manager purchase-page roles can receive goods.");
                return;
            }

            var purchase = GetSelectedPurchase();
            if (purchase == null)
            {
                ShowInfo("Select a purchase order first.");
                return;
            }

            if (!PurchaseReceiptRules.IsReceivableStatus(purchase.Status))
            {
                ShowInfo("Only Active and PartiallyReceived purchase orders can be received.");
                return;
            }

            using var dialog = new PurchaseReceiveForm(_service, _productService, _userSession, purchase);
            dialog.ShowDialog(this);
            if (dialog.Updated)
            {
                await LoadAsync(CancellationToken);
            }
        }

        private async Task ChangePurchaseStatusAsync(string action)
        {
            if (!CanManagePurchases())
            {
                ShowError("Only the existing Admin or Manager purchase-page roles can change purchase status.");
                return;
            }

            var purchase = GetSelectedPurchase();
            if (purchase == null)
            {
                ShowInfo("Select a purchase order first.");
                return;
            }

            var currentUserId = _userSession.CurrentUser?.Id ?? 0;
            if (currentUserId <= 0)
            {
                ShowError("The signed-in user identity is invalid.");
                return;
            }

            var allowed = action switch
            {
                "Hold" => purchase.Status is "Active" or "PartiallyReceived",
                "Release" => purchase.Status == "Hold",
                "Cancel" => purchase.Status is "Active" or "Hold" or "PartiallyReceived",
                _ => false
            };
            if (!allowed)
            {
                ShowInfo($"The {action} action is not available for a purchase with status {purchase.Status}.");
                return;
            }

            if (!ShowConfirm($"{action} purchase order '{purchase.InvoiceNo}'?")) return;

            await RunAsync(async cancellationToken =>
            {
                switch (action)
                {
                    case "Hold":
                        await _service.HoldPurchaseAsync(purchase.Id, currentUserId, cancellationToken: cancellationToken);
                        break;
                    case "Release":
                        await _service.ReleasePurchaseAsync(purchase.Id, currentUserId, cancellationToken);
                        break;
                    case "Cancel":
                        await _service.CancelPurchaseAsync(purchase.Id, currentUserId, cancellationToken: cancellationToken);
                        break;
                }

                await LoadAsync(cancellationToken);
            });
        }

        private void UpdateLifecycleActionStates()
        {
            var purchase = GetSelectedPurchase();
            var canManage = CanManagePurchases();
            _receiveButton.Enabled = canManage && purchase != null && PurchaseReceiptRules.IsReceivableStatus(purchase.Status);
            _holdButton.Enabled = canManage && purchase?.Status is "Active" or "PartiallyReceived";
            _releaseButton.Enabled = canManage && purchase?.Status == "Hold";
            _cancelButton.Enabled = canManage && purchase?.Status is "Active" or "Hold" or "PartiallyReceived";
        }

        private bool CanManagePurchases()
        {
            return _userSession.IsAuthenticated
                && (_userSession.HasRole("Admin") || _userSession.HasRole("Manager"));
        }

        private Purchase? GetSelectedPurchase()
        {
            return _gridView.FocusedRowHandle >= 0
                ? _gridView.GetRow(_gridView.FocusedRowHandle) as Purchase
                : null;
        }
    }
}
