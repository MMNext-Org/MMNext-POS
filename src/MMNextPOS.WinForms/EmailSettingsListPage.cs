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
    /// List page for Email Settings entity using the generic ListPage base class.
    /// </summary>
    public partial class EmailSettingsListPage : ListPage<EmailSetting, IEmailSettingService>
    {
        public EmailSettingsListPage(IEmailSettingService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Email Settings";

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "SmtpHost", HeaderText = "SMTP Host", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "SmtpPort", HeaderText = "Port", Width = 80, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "SmtpUsername", HeaderText = "Username", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "FromAddress", HeaderText = "From Address", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "FromName", HeaderText = "From Name", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "EnableTls", HeaderText = "TLS", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsActive", HeaderText = "Active", Width = 70, Visible = true }
            });
        }

        protected override async Task<IEnumerable<EmailSetting>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<EmailSettingEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new EmailSetting();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(EmailSetting entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<EmailSettingEditForm>();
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
