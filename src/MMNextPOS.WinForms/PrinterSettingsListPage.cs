using System;
using System.Collections.Generic;
using System.Linq;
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
    /// List page for printer configurations using the generic ListPage base class.
    /// </summary>
    public partial class PrinterSettingsListPage : ListPage<PrinterSetting, IPrinterSettingService>
    {
        public PrinterSettingsListPage(IPrinterSettingService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Printers";

        protected override void ConfigureColumns(GridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new GridColumn { FieldName = "Id", Caption = "ID", Width = 60, Visible = true },
                new GridColumn { FieldName = "Code", Caption = "Code", Width = 130, Visible = true },
                new GridColumn { FieldName = "Name", Caption = "Name", Width = 180, Visible = true },
                new GridColumn { FieldName = "PrinterName", Caption = "Printer", Width = 190, Visible = true },
                new GridColumn { FieldName = "DocumentType", Caption = "Document", Width = 100, Visible = true },
                new GridColumn { FieldName = "PaperSize", Caption = "Paper", Width = 80, Visible = true },
                new GridColumn { FieldName = "PaperWidthMm", Caption = "Width (mm)", Width = 90, Visible = true },
                new GridColumn { FieldName = "CharactersPerLine", Caption = "Chars/Line", Width = 90, Visible = true },
                new GridColumn { FieldName = "Copies", Caption = "Copies", Width = 70, Visible = true },
                new GridColumn { FieldName = "OpenCashDrawer", Caption = "Drawer", Width = 70, Visible = true },
                new GridColumn { FieldName = "AutoCut", Caption = "Auto Cut", Width = 75, Visible = true },
                new GridColumn { FieldName = "IsDefault", Caption = "Default", Width = 70, Visible = true },
                new GridColumn { FieldName = "IsActive", Caption = "Active", Width = 70, Visible = true }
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
