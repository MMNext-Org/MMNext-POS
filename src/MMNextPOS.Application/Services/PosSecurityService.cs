using System;
using System.Collections.Generic;
using System.Linq;
using BCryptNet = BCrypt.Net.BCrypt;

namespace MMNextPOS.Application.Services
{
    /// <summary>Granular POS permissions (menu visibility alone is not authorization).</summary>
    public static class PosPermissions
    {
        public const string SaleCreate = "sale.create";
        public const string SaleHold = "sale.hold";
        public const string SaleVoid = "sale.void";
        public const string SaleRefund = "sale.refund";
        public const string DiscountApply = "discount.apply";
        public const string DiscountOverride = "discount.override";
        public const string PriceOverride = "price.override";
        public const string ReceiptReprint = "receipt.reprint";
        public const string DrawerOpen = "drawer.open";
        public const string CashShiftClose = "cashshift.close";
        public const string StockAdjust = "stock.adjust";
        public const string StocktakeApprove = "stocktake.approve";
        public const string ReportView = "report.view";
        public const string ReportProfit = "report.profit";
        public const string UserManage = "user.manage";
        public const string SettingsManage = "settings.manage";
        public const string BackupRestore = "backup.restore";
    }

    public interface IPosSecurityService
    {
        bool HasPermission(string roleCode, string permission);
        bool RequiresManagerApproval(string action, decimal discountPercent = 0m, decimal amount = 0m);
        string HashPin(string pin);
        bool VerifyPin(string pin, string? pinHash);
        bool IsPinLockedOut(int failedAttempts, DateTime? lastFailureAt, DateTime nowUtc);
    }

    /// <summary>
    /// Role permissions, manager-approval thresholds and cashier PIN login
    /// (fast user switching at the till). PINs are BCrypt-hashed like passwords,
    /// never stored or logged in plain text, with lockout after repeated failures.
    /// </summary>
    public sealed class PosSecurityService : IPosSecurityService
    {
        private static readonly Dictionary<string, HashSet<string>> Matrix =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["Admin"] = new() { PosPermissions.SaleCreate, PosPermissions.SaleHold, PosPermissions.SaleVoid,
                    PosPermissions.SaleRefund, PosPermissions.DiscountApply, PosPermissions.DiscountOverride,
                    PosPermissions.PriceOverride, PosPermissions.ReceiptReprint, PosPermissions.DrawerOpen,
                    PosPermissions.CashShiftClose, PosPermissions.StockAdjust, PosPermissions.StocktakeApprove,
                    PosPermissions.ReportView, PosPermissions.ReportProfit, PosPermissions.UserManage,
                    PosPermissions.SettingsManage, PosPermissions.BackupRestore },
                ["Manager"] = new() { PosPermissions.SaleCreate, PosPermissions.SaleHold, PosPermissions.SaleVoid,
                    PosPermissions.SaleRefund, PosPermissions.DiscountApply, PosPermissions.DiscountOverride,
                    PosPermissions.PriceOverride, PosPermissions.ReceiptReprint, PosPermissions.DrawerOpen,
                    PosPermissions.CashShiftClose, PosPermissions.StockAdjust, PosPermissions.StocktakeApprove,
                    PosPermissions.ReportView, PosPermissions.ReportProfit },
                ["Cashier"] = new() { PosPermissions.SaleCreate, PosPermissions.SaleHold,
                    PosPermissions.DiscountApply, PosPermissions.ReceiptReprint },
                ["Warehouse"] = new() { PosPermissions.StockAdjust, PosPermissions.ReportView },
            };

        public bool HasPermission(string roleCode, string permission)
            => roleCode != null && permission != null
               && Matrix.TryGetValue(roleCode.Trim(), out var set) && set.Contains(permission);

        public bool RequiresManagerApproval(string action, decimal discountPercent = 0m, decimal amount = 0m)
        {
            var a = (action ?? string.Empty).Trim().ToLowerInvariant();
            return a switch
            {
                "void" => true,
                "refund" => amount > 0, // any refund is manager-approved at the till
                "discount" => discountPercent > 10m,
                "priceoverride" => true,
                "draweropen" => true, // no-sale drawer open
                "stockadjust" => true,
                _ => false,
            };
        }

        public string HashPin(string pin)
        {
            ValidatePin(pin);
            return BCryptNet.HashPassword(pin, BCryptNet.GenerateSalt(10));
        }

        public bool VerifyPin(string pin, string? pinHash)
        {
            if (string.IsNullOrEmpty(pin) || string.IsNullOrEmpty(pinHash)) return false;
            try { return BCryptNet.Verify(pin, pinHash); }
            catch { return false; }
        }

        public bool IsPinLockedOut(int failedAttempts, DateTime? lastFailureAt, DateTime nowUtc)
            => failedAttempts >= 5 && lastFailureAt.HasValue
               && nowUtc - lastFailureAt.Value < TimeSpan.FromMinutes(5);

        private static void ValidatePin(string pin)
        {
            if (string.IsNullOrEmpty(pin) || pin.Length < 4 || pin.Length > 6 || !pin.All(char.IsDigit))
                throw new ArgumentException("PIN must be 4-6 digits.", nameof(pin));
        }
    }
}
