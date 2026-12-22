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
    /// List page for Currencies entity using the generic ListPage base class.
    /// </summary>
    public partial class CurrenciesListPage : ListPage<Currency, ICurrencyService>
    {
        public CurrenciesListPage(ICurrencyService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Currencies";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Code", HeaderText = "Code", Width = 80, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Name", HeaderText = "Name", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Symbol", HeaderText = "Symbol", Width = 80, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "ExchangeRate", HeaderText = "Exchange Rate", Width = 120, Visible = true, DefaultCellStyle = { Format = "n4" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsActive", HeaderText = "Active", Width = 70, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsDefault", HeaderText = "Default", Width = 70, Visible = true }
            });
        }

        protected override async Task<IEnumerable<Currency>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<CurrencyEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Currency();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Currency entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<CurrencyEditForm>();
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
