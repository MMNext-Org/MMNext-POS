using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Default implementation of IUserSession.
    /// </summary>
    public class UserSession : IUserSession
    {
        private User? _currentUser;

        public User? CurrentUser
        {
            get => _currentUser;
            set
            {
                _currentUser = value;
                // Tenant follows the logged-in user's company; default tenant otherwise.
                TenantContext.CurrentTenantIdValue = value?.CompanyId ?? TenantConstants.DefaultTenantId;
            }
        }

        public IReadOnlyList<Role> Roles { get; set; } = Array.Empty<Role>();

        public bool IsAuthenticated => CurrentUser != null;

        public bool HasRole(string roleCode)
        {
            if (string.IsNullOrWhiteSpace(roleCode) || Roles == null)
                return false;

            return Roles.Any(r => string.Equals(r.Code, roleCode, StringComparison.OrdinalIgnoreCase));
        }

        public void Clear()
        {
            CurrentUser = null;
            TenantContext.ResetCurrent();
            Roles = Array.Empty<Role>();
        }
    }
}
