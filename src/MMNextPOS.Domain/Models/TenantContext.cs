using System;
using System.Threading;

namespace MMNextPOS.Domain.Models
{
    /// <summary>Tenant (company) isolation constants. TenantId == Company.Id.</summary>
    public static class TenantConstants
    {
        /// <summary>
        /// Default tenant for existing single-company installs. All pre-SaaS rows
        /// are backfilled to this tenant by migration 021, so current installs
        /// keep working unchanged.
        /// </summary>
        public const int DefaultTenantId = 1;
    }

    /// <summary>Entity that belongs to exactly one tenant (company).</summary>
    public interface ITenantEntity
    {
        int TenantId { get; set; }
    }

    /// <summary>Ambient current-tenant accessor used by the repository layer.</summary>
    public interface ITenantContext
    {
        int CurrentTenantId { get; set; }
        void Reset();
    }

    /// <summary>
    /// AsyncLocal-backed tenant context. WinForms is a single session: the
    /// tenant is set once at login from User.CompanyId. In the future SaaS
    /// host it is set per request. Defaults to the default tenant so existing
    /// single-company installs and tests are unaffected.
    /// </summary>
    public sealed class TenantContext : ITenantContext
    {
        private static readonly AsyncLocal<int?> Current = new();

        public static int CurrentTenantIdValue
        {
            get => Current.Value ?? TenantConstants.DefaultTenantId;
            set => Current.Value = value > 0 ? value : TenantConstants.DefaultTenantId;
        }

        public int CurrentTenantId
        {
            get => CurrentTenantIdValue;
            set => CurrentTenantIdValue = value;
        }

        public void Reset() => Current.Value = null;

        public static void ResetCurrent() => Current.Value = null;
    }
}
