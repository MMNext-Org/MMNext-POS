using System;
using System.ComponentModel.DataAnnotations;

namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// One-time activation code issued when a tenant is provisioned.
    /// Only the SHA-256 hash of the code is stored; the plaintext code is
    /// shown to the tenant exactly once at provisioning time.
    /// Status: Pending, Activated, Expired, Revoked.
    /// </summary>
    public class TenantActivationCode : EntityBase
    {
        /// <summary>SHA-256 hex hash of the normalized activation code.</summary>
        [Required]
        [MaxLength(64)]
        public string CodeHash { get; set; } = string.Empty;

        [MaxLength(20)]
        public string Status { get; set; } = "Pending";

        public DateTime ExpiresAt { get; set; }

        public DateTime? ActivatedAt { get; set; }

        [MaxLength(200)]
        public string? ActivatedDeviceId { get; set; }
    }
}
