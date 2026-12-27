using System;
using System.ComponentModel.DataAnnotations;

namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// Base class for all domain entities. Provides identity and audit fields.
    /// </summary>
    public abstract class EntityBase : ITenantEntity
    {
        [Key]
        public int Id { get; set; }

        /// <summary>Owning tenant (Company.Id). Existing installs use the default tenant.</summary>
        public int TenantId { get; set; } = TenantConstants.DefaultTenantId;

        /// <summary>UTC timestamp of creation.</summary>
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>UTC timestamp of last update.</summary>
        public DateTime? UpdatedAt { get; set; }

        /// <summary>User id of the creator.</summary>
        public int? CreatedBy { get; set; }

        /// <summary>User id of the last updater.</summary>
        public int? UpdatedBy { get; set; }

        /// <summary>Soft delete flag. When true, entity is logically deleted but retained in DB.</summary>
        public bool IsDeleted { get; set; }
    }
}
