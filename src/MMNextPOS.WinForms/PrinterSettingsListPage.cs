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
    /// List page for printer configurations using the generic ListPage base class.
    /// </summary>
    public partial class PrinterSettingsListPage : ListPage<PrinterSetting, IPrinterSettingService>
    {
        public PrinterSettingsListPage(IPrinterSettingService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Printers";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Code", HeaderText = "Code", Width = 130, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Name", HeaderText = "Name", Width = 180, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "PrinterName", HeaderText = "Printer", Width = 190, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "DocumentType", HeaderText = "Document", Width = 100, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "PaperSize", HeaderText = "Paper", Width = 80, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "PaperWidthMm", HeaderText = "Width (mm)", Width = 90, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "CharactersPerLine", HeaderText = "Chars/Line", Width = 90, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Copies", HeaderText = "Copies", Width = 70, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "OpenCashDrawer", HeaderText = "Drawer", Width = 70, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "AutoCut", HeaderText = "Auto Cut", Width = 75, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsDefault", HeaderText = "Default", Width = 70, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsActive", HeaderText = "Active", Width = 70, Visible = true }
            });
        }

        protected override async Task<IEnumerable<PrinterSetting>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetActiveAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<PrinterSettingEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new PrinterSetting();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                if (entity.IsDefault)
                    await _service.SetDefaultAsync(entity.Id, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(PrinterSetting entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<PrinterSettingEditForm>();
            dialog.LoadEntityData(entity);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var wasDefault = entity.IsDefault;
                dialog.SaveEntityData(entity);
                await _service.UpdateAsync(entity, CancellationToken);
                if (entity.IsDefault && !wasDefault)
                    await _service.SetDefaultAsync(entity.Id, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteAsync(id, cancellationToken);
        }
    }
}
