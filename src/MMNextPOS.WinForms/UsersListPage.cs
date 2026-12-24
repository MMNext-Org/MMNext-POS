using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// List page for Users entity using the generic ListPage base class.
    /// </summary>
    public partial class UsersListPage : ListPage<User, IUserService>
    {
        public UsersListPage(IUserService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Users";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            var setPinButton = AppendToolbarButton("Set PIN", async (s, e) => await OnSetPinAsync(), 90);
            setPinButton.ToolTip = "Set/clear the cashier PIN used for fast PIN login at the till";
        }

        private async Task OnSetPinAsync()
        {
            var user = SelectedEntity;
            if (user == null)
            {
                ShowInfo("Please select a user first.");
                return;
            }
            var auth = _serviceProvider.GetService<IPosAuthService>();
            if (auth == null)
            {
                ShowError("PIN service is not available.");
                return;
            }

            using var dialog = new PinPadDialog(user.Username);
            dialog.Text = $"Set PIN — {user.Username}";
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (!string.Equals(dialog.Username, user.Username, StringComparison.OrdinalIgnoreCase))
            {
                ShowError("Username in the dialog must match the selected user.");
                return;
            }
            try
            {
                await auth.SetPinAsync(user.Id, dialog.Pin, CancellationToken);
                ShowInfo($"PIN set for {user.Username}. They can now use Cashier PIN Login.");
            }
            catch (Exception ex)
            {
                ShowError($"Failed to set PIN: {ex.Message}");
            }
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "ID", Width = 60, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Username", HeaderText = "Username", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "FullName", HeaderText = "Full Name", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Email", HeaderText = "Email", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "Phone", HeaderText = "Phone", Width = 120, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "LastLoginAt", HeaderText = "Last Login", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "IsActive", HeaderText = "Active", Width = 70, Visible = true }
            });
        }

        protected override async Task<IEnumerable<User>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return await _service.GetAllAsync(cancellationToken);
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<UserEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new User();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(User entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<UserEditForm>();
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
