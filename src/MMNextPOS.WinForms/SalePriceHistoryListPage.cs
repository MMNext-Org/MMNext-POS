using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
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

        protected override void ConfigureColumns(GridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new GridColumn { FieldName = "Id", Caption = "ID", Width = 60, Visible = true },
                new GridColumn { FieldName = "ProductId", Caption = "Product ID", Width = 100, Visible = true },
                new GridColumn { FieldName = "OldPrice", Caption = "Old Price", Width = 120, Visible = true },
                new GridColumn { FieldName = "NewPrice", Caption = "New Price", Width = 120, Visible = true },
                new GridColumn { FieldName = "EffectiveDate", Caption = "Effective Date", Width = 140, Visible = true },
                new GridColumn { FieldName = "ChangedByUserId", Caption = "Changed By", Width = 100, Visible = true },
                new GridColumn { FieldName = "Reason", Caption = "Reason", Width = 240, Visible = true }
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

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteAsync(id, cancellationToken);
        }
    }
}
