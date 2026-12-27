using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Till permission gate shared by checkout, void/refund, cash shift and
    /// stocktake: if the signed-in user's role already holds the permission
    /// the action proceeds; otherwise a manager must approve with password
    /// or PIN (ManagerApprovalDialog) and the approval is audit-logged.
    /// Menu visibility alone is never treated as authorization.
    /// </summary>
    public static class PosUiGuard
    {
        private static string? _terminalId;

        /// <summary>
        /// Stable id of this till (machine name + device fingerprint
        /// prefix), stamped on every sale for multi-terminal reporting.
        /// </summary>
        public static string TerminalId(IServiceProvider? serviceProvider = null)
        {
            if (_terminalId != null) return _terminalId;
            string? hash = null;
            try
            {
                hash = serviceProvider?.GetService<IDeviceFingerprintService>()?.GetCurrent().Hash;
            }
            catch
            {
                // Fingerprint is best-effort; machine name alone still identifies the till.
            }
            _terminalId = TerminalIdFactory.FromMachine(Environment.MachineName, hash);
            return _terminalId;
        }

        /// <summary>True when the current session's roles hold the permission.</summary>
        public static bool CurrentUserHasPermission(IServiceProvider serviceProvider, string permission)
        {
            var session = serviceProvider.GetService<IUserSession>();
            var auth = serviceProvider.GetService<IPosAuthService>();
            if (session == null || auth == null || !session.IsAuthenticated) return false;
            return auth.RolesHavePermission(session.Roles.Select(r => r.Code), permission);
        }

        /// <summary>
        /// Allows the action when the current user holds
        /// <paramref name="permission"/>, otherwise prompts for manager
        /// approval. Returns the approving manager (null when the current
        /// user was allowed on their own permission).
        /// </summary>
        public static async Task<(bool Allowed, User? Approver)> EnsurePermissionAsync(
            Form owner,
            IServiceProvider serviceProvider,
            string permission,
            string actionLabel)
        {
            if (CurrentUserHasPermission(serviceProvider, permission))
                return (true, null);

            var auth = serviceProvider.GetService<IPosAuthService>();
            if (auth == null)
            {
                MessageBox.Show(owner,
                    FormLocalizer.TranslateMessage("Manager approval is not available (auth service missing). Action blocked."),
                    FormLocalizer.Translate("Manager Approval"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return (false, null);
            }

            using var dialog = new ManagerApprovalDialog(auth, permission, actionLabel);
            if (dialog.ShowDialog(owner) != DialogResult.OK || dialog.Approver == null)
                return (false, null);

            // Audit the override: who approved what, for whom.
            try
            {
                var audit = serviceProvider.GetService<IAuditService>();
                var session = serviceProvider.GetService<IUserSession>();
                if (audit != null)
                {
                    await audit.LogAsync(
                        entityName: "ManagerApproval",
                        entityId: dialog.Approver.Id,
                        action: permission,
                        oldValues: null,
                        newValues: new { Permission = permission, Action = actionLabel },
                        userId: dialog.Approver.Id,
                        userName: dialog.Approver.Username,
                        description: $"Manager {dialog.Approver.Username} approved '{actionLabel}' " +
                                     $"for {session?.CurrentUser?.Username ?? "unknown cashier"}");
                }
            }
            catch
            {
                // Approval already verified; an audit write failure must not
                // silently re-block a manager-approved till action.
            }
            return (true, dialog.Approver);
        }
    }
}
