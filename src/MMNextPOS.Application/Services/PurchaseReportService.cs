using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class PurchaseReportService : IPurchaseReportService
    {
        private readonly IReportMenusRepository _reportMenuRepo;
        private readonly IPurchaseRepository _purchaseRepo;
        private readonly IPurchaseDetailRepository _purchaseDetailRepo;
        private readonly IPurchaseReturnRepository _purchaseReturnRepo;
        private readonly IPurchaseReturnDetailRepository _purchaseReturnDetailRepo;
        private readonly IProductRepository _productRepo;
        private readonly IPaymentRepository _paymentRepo;
        private readonly IAuditService _auditService;
        private readonly IUserSession _userSession;
        private readonly IMenuRoleService _menuRoleService;

        public PurchaseReportService(
            IReportMenusRepository reportMenuRepo,
            IPurchaseRepository purchaseRepo,
            IPurchaseDetailRepository purchaseDetailRepo,
            IPurchaseReturnRepository purchaseReturnRepo,
            IPurchaseReturnDetailRepository purchaseReturnDetailRepo,
            IProductRepository productRepo,
            IPaymentRepository paymentRepo,
            IAuditService auditService,
            IUserSession userSession,
            IMenuRoleService menuRoleService)
        {
            _reportMenuRepo = reportMenuRepo ?? throw new ArgumentNullException(nameof(reportMenuRepo));
            _purchaseRepo = purchaseRepo ?? throw new ArgumentNullException(nameof(purchaseRepo));
            _purchaseDetailRepo = purchaseDetailRepo ?? throw new ArgumentNullException(nameof(purchaseDetailRepo));
            _purchaseReturnRepo = purchaseReturnRepo ?? throw new ArgumentNullException(nameof(purchaseReturnRepo));
            _purchaseReturnDetailRepo = purchaseReturnDetailRepo ?? throw new ArgumentNullException(nameof(purchaseReturnDetailRepo));
            _productRepo = productRepo ?? throw new ArgumentNullException(nameof(productRepo));
            _paymentRepo = paymentRepo ?? throw new ArgumentNullException(nameof(paymentRepo));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
            _menuRoleService = menuRoleService ?? throw new ArgumentNullException(nameof(menuRoleService));
        }

        /// <summary>
        /// Treat a date-only end value as an inclusive calendar day, while preserving
        /// an exact inclusive boundary when the caller provides a time component.
        /// </summary>
        private static bool IsWithinPurchaseDateRange(DateTime purchaseDate, DateTime fromDate, DateTime toDate)
        {
            var hasDateOnlyEndDate = toDate.TimeOfDay == TimeSpan.Zero;
            return purchaseDate >= fromDate &&
                (hasDateOnlyEndDate ? purchaseDate.Date <= toDate.Date : purchaseDate <= toDate);
        }

        private static DateTime GetInclusivePaymentRangeEnd(DateTime toDate)
        {
            if (toDate.TimeOfDay != TimeSpan.Zero || toDate.Date == DateTime.MaxValue.Date)
            {
                return toDate.TimeOfDay == TimeSpan.Zero ? DateTime.MaxValue : toDate;
            }

            return toDate.Date.AddDays(1).AddTicks(-1);
        }

        public async Task<byte[]> GeneratePurchaseInvoiceReportAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            await _auditService.LogAsync(nameof(PurchaseReportService), purchaseId, "GeneratePurchaseInvoiceReport", null, null, 1, "System", $"Generated purchase invoice report for purchase {purchaseId}", cancellationToken).ConfigureAwait(false);

            var purchase = await _purchaseRepo.GetByIdAsync(purchaseId, cancellationToken).ConfigureAwait(false);
            if (purchase == null)
            {
                throw new KeyNotFoundException($"Purchase {purchaseId} not found");
            }

            var details = await _purchaseDetailRepo.GetAllAsync(cancellationToken);
            var purchaseDetails = details.Where(d => d.PurchaseId == purchaseId).ToList();

            // Get product names for all details
            var productIds = purchaseDetails.Select(d => d.ProductId).Distinct().ToList();
            var products = new Dictionary<int, string>();
            foreach (var productId in productIds)
            {
                var product = await _productRepo.GetByIdAsync(productId, cancellationToken);
                products[productId] = product?.Name ?? "Unknown";
            }

            var reportData = new
            {
                ReportTitle = "Purchase Invoice Report",
                InvoiceNo = purchase.InvoiceNo,
                PurchaseDate = purchase.PurchaseDate,
                SupplierId = purchase.SupplierId,
                TotalAmount = purchase.TotalAmount,
                DiscountAmount = purchase.DiscountAmount,
                TaxAmount = purchase.TaxAmount,
                NetAmount = purchase.NetAmount,
                Status = purchase.Status,
                LineItems = purchaseDetails.Select(d => new
                {
                    ProductName = products.TryGetValue(d.ProductId, out var name) ? name : "Unknown",
                    Quantity = d.Quantity,
                    UnitPrice = d.UnitPrice,
                    DiscountAmount = d.DiscountAmount,
                    TaxAmount = d.TaxAmount,
                    LineTotal = d.LineTotal
                }).ToList()
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        public async Task<byte[]> GeneratePurchaseInvoiceReportByNoAsync(string invoiceNo, CancellationToken cancellationToken = default)
        {
            return await Task.Run(() =>
    {
        var reportData = new
        {
            ReportTitle = "Purchase Invoice Report",
            InvoiceNo = invoiceNo,
            GeneratedAt = DateTime.UtcNow
        };

        var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        return System.Text.Encoding.UTF8.GetBytes(json);
    });
        }

        public async Task<byte[]> GeneratePurchaseHistoryReportAsync(int? supplierId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            await _auditService.LogAsync(nameof(PurchaseReportService), supplierId ?? 0, "GeneratePurchaseHistoryReport", null, null, 1, "System", $"Generated purchase history report from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}", cancellationToken).ConfigureAwait(false);

            var allPurchases = await _purchaseRepo.GetAllAsync(cancellationToken);

            var purchases = allPurchases.AsQueryable()
                .Where(p => supplierId.HasValue ? p.SupplierId == supplierId.Value : true)
                .Where(p => IsWithinPurchaseDateRange(p.PurchaseDate, fromDate, toDate))
                .OrderByDescending(p => p.PurchaseDate)
                .Take(50)
                .ToList();

            var reportData = new
            {
                ReportTitle = "Purchase History Report",
                FromDate = fromDate,
                ToDate = toDate,
                TotalPurchases = purchases.Count,
                TotalAmount = purchases.Sum(p => p.TotalAmount),
                Purchases = purchases.Select(p => new
                {
                    InvoiceNo = p.InvoiceNo,
                    PurchaseDate = p.PurchaseDate,
                    SupplierId = p.SupplierId,
                    TotalAmount = p.TotalAmount
                }).ToList()
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        public async Task<byte[]> GeneratePurchaseByDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            await _auditService.LogAsync(nameof(PurchaseReportService), 0, "GeneratePurchaseByDateRangeReport", null, null, 1, "System", $"Generated purchase by date range report from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}", cancellationToken).ConfigureAwait(false);

            var allPurchases = await _purchaseRepo.GetAllAsync(cancellationToken);

            var purchases = allPurchases.AsQueryable()
                .Where(p => IsWithinPurchaseDateRange(p.PurchaseDate, fromDate, toDate))
                .OrderByDescending(p => p.PurchaseDate)
                .ToList();

            var reportData = new
            {
                ReportTitle = "Purchase by Date Range Report",
                FromDate = fromDate,
                ToDate = toDate,
                TotalPurchases = purchases.Count,
                TotalAmount = purchases.Sum(p => p.TotalAmount),
                Purchases = purchases.Select(p => new
                {
                    InvoiceNo = p.InvoiceNo,
                    PurchaseDate = p.PurchaseDate,
                    SupplierId = p.SupplierId,
                    TotalAmount = p.TotalAmount
                }).ToList()
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        public async Task<byte[]> GeneratePurchaseSummaryByProductAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            await _auditService.LogAsync(nameof(PurchaseReportService), 0, "GeneratePurchaseSummaryByProductReport", null, null, 1, "System", $"Generated purchase summary by product report from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}", cancellationToken).ConfigureAwait(false);

            var allPurchases = await _purchaseRepo.GetAllAsync(cancellationToken);
            var relevantPurchases = allPurchases
                .Where(p => IsWithinPurchaseDateRange(p.PurchaseDate, fromDate, toDate))
                .ToList();

            // Get purchase details for relevant purchases
            var purchaseIds = relevantPurchases.Select(p => p.Id).ToList();
            var allDetails = await _purchaseDetailRepo.GetAllAsync(cancellationToken);
            var relevantDetails = allDetails.Where(d => purchaseIds.Contains(d.PurchaseId)).ToList();

            // Get product names for all details
            var productIds = relevantDetails.Select(d => d.ProductId).Distinct().ToList();
            var products = new Dictionary<int, string>();
            foreach (var productId in productIds)
            {
                var product = await _productRepo.GetByIdAsync(productId, cancellationToken);
                products[productId] = product?.Name ?? "Unknown";
            }

            var summaryByProduct = relevantDetails
                .GroupBy(d => products.TryGetValue(d.ProductId, out var name) ? name : "Unknown")
                .Select(g => new
                {
                    ProductName = g.Key,
                    TotalQuantity = g.Sum(d => d.Quantity),
                    TotalAmount = g.Sum(d => d.LineTotal)
                })
                .OrderByDescending(x => x.TotalAmount)
                .ToList();

            var reportData = new
            {
                ReportTitle = "Purchase Summary by Product Report",
                FromDate = fromDate,
                ToDate = toDate,
                GroupBy = "Product",
                Items = summaryByProduct
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        public async Task<byte[]> GeneratePurchaseSummaryByVendorAsync(int? vendorId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            await _auditService.LogAsync(nameof(PurchaseReportService), vendorId ?? 0, "GeneratePurchaseSummaryByVendorReport", null, null, 1, "System", $"Generated purchase summary by vendor report from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}", cancellationToken).ConfigureAwait(false);

            var allPurchases = await _purchaseRepo.GetAllAsync(cancellationToken);
            var query = allPurchases
                .Where(p => IsWithinPurchaseDateRange(p.PurchaseDate, fromDate, toDate));

            if (vendorId.HasValue)
                query = query.Where(p => p.SupplierId == vendorId.Value);

            var purchases = query.ToList();

            var summary = purchases
                .GroupBy(p => p.SupplierId)
                .Select(g => new
                {
                    SupplierId = g.Key,
                    TotalPurchases = g.Count(),
                    TotalAmount = g.Sum(p => p.TotalAmount)
                })
                .OrderByDescending(x => x.TotalAmount)
                .ToList();

            var reportData = new
            {
                ReportTitle = "Purchase Summary by Vendor Report",
                FromDate = fromDate,
                ToDate = toDate,
                VendorId = vendorId,
                Items = summary
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        private async Task EnsureCanViewPurchaseReturnReportAsync(CancellationToken cancellationToken)
        {
            const string reportCode = "PURCHASE_RETURN";
            if (!_userSession.IsAuthenticated || _userSession.Roles == null)
            {
                throw new UnauthorizedAccessException($"The current user is not allowed to view report '{reportCode}'.");
            }

            var roleIds = _userSession.Roles
                .Where(role => role.Id > 0 && role.IsActive && !role.IsDeleted)
                .Select(role => role.Id)
                .ToHashSet();
            if (roleIds.Count == 0)
            {
                throw new UnauthorizedAccessException($"The current user is not allowed to view report '{reportCode}'.");
            }

            var reportMenus = await _reportMenuRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var reportMenu = reportMenus.FirstOrDefault(menu =>
                string.Equals(menu.Code, reportCode, StringComparison.OrdinalIgnoreCase))
                ?? reportMenus.FirstOrDefault(menu =>
                    BuiltInReportRequestParser.TryResolveKind(menu.Code, out var menuKind)
                    && menuKind == BuiltInReportKind.PurchaseReturn)
                ?? new ReportMenus { Code = reportCode, IsReport = true };
            if (!reportMenu.IsReport)
            {
                throw new NotSupportedException($"No data-backed report or configured layout is available for '{reportCode}'.");
            }

            var menuRoles = await _menuRoleService.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var hasViewGrant = menuRoles.Any(permission =>
                !permission.IsDeleted
                && permission.CanView
                && roleIds.Contains(permission.RoleId)
                && BuiltInReportRequestParser.TryResolveKind(permission.MenuCode, out var permissionKind)
                && permissionKind == BuiltInReportKind.PurchaseReturn);
            if (!hasViewGrant)
            {
                throw new UnauthorizedAccessException($"The current user is not allowed to view report '{reportCode}'.");
            }
        }

        public async Task<byte[]> GeneratePurchaseReturnReportAsync(int returnId, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewPurchaseReturnReportAsync(cancellationToken).ConfigureAwait(false);

            var purchaseReturn = await _purchaseReturnRepo.GetByIdAsync(returnId, cancellationToken).ConfigureAwait(false);
            if (purchaseReturn == null)
            {
                throw new KeyNotFoundException($"ဝယ်ယူပြန်အပ်မှု {returnId} မတွေ့ပါ။");
            }

            var details = await _purchaseReturnDetailRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var returnDetails = details.Where(d => d.PurchaseReturnId == returnId).ToList();

            // အသေးစိတ်လိုင်းများအတွက် ကုန်ပစ္စည်းအမည်များကို ရယူပါ။
            var productIds = returnDetails.Select(d => d.ProductId).Distinct().ToList();
            var products = new Dictionary<int, string>();
            foreach (var productId in productIds)
            {
                var product = await _productRepo.GetByIdAsync(productId, cancellationToken).ConfigureAwait(false);
                products[productId] = product?.Name ?? "မသိရသေးပါ";
            }

            var reportData = new
            {
                ReportTitle = "ဝယ်ယူပြန်အပ်မှု အစီရင်ခံစာ",
                ReturnNo = purchaseReturn.ReturnNo,
                ReturnDate = purchaseReturn.ReturnDate,
                PurchaseId = purchaseReturn.PurchaseId,
                SupplierId = purchaseReturn.SupplierId,
                TotalAmount = purchaseReturn.TotalAmount,
                Reason = purchaseReturn.Reason,
                Notes = purchaseReturn.Notes,
                Status = purchaseReturn.Status,
                LineItems = returnDetails.Select(d => new
                {
                    ProductId = d.ProductId,
                    ProductName = products.TryGetValue(d.ProductId, out var name) ? name : "မသိရသေးပါ",
                    Quantity = d.Quantity,
                    ReceivedQuantity = d.ReceivedQuantity,
                    UnitPrice = d.UnitPrice,
                    // သမိုင်းမှတ်တမ်းပါ လျှော့စျေးနှင့် အဝိုင်းချမှု မပြောင်းစေရန် သိမ်းထားသော တန်ဖိုးကို သုံးပါ။
                    LineTotal = d.LineTotal,
                    Notes = d.Notes
                }).ToList()
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            var reportBytes = System.Text.Encoding.UTF8.GetBytes(json);
            await _auditService.LogAsync(nameof(PurchaseReportService), returnId, "GeneratePurchaseReturnReport", null, null, 1, "System", $"ဝယ်ယူပြန်အပ်မှု {returnId} အတွက် အစီရင်ခံစာ ထုတ်ခဲ့သည်။", cancellationToken).ConfigureAwait(false);
            return reportBytes;
        }

        public async Task<byte[]> GeneratePurchaseReturnSummaryAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewPurchaseReturnReportAsync(cancellationToken).ConfigureAwait(false);

            await _auditService.LogAsync(nameof(PurchaseReportService), 0, "GeneratePurchaseReturnSummaryReport", null, null, 1, "System", $"Generated purchase return summary report from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}", cancellationToken).ConfigureAwait(false);

            var allReturns = await _purchaseReturnRepo.GetAllAsync(cancellationToken);
            var hasDateOnlyEndDate = toDate.TimeOfDay == TimeSpan.Zero;
            var returns = allReturns
                .Where(r => r.ReturnDate >= fromDate &&
                    (hasDateOnlyEndDate ? r.ReturnDate.Date <= toDate.Date : r.ReturnDate <= toDate))
                .Where(r => !string.Equals(r.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
                .ToList();

            var reportData = new
            {
                ReportTitle = "Purchase Return Summary Report",
                FromDate = fromDate,
                ToDate = toDate,
                TotalReturns = returns.Count,
                TotalReturnDocumentAmount = returns.Sum(r => r.TotalAmount),
                RefundSettlementStatus = "Not tracked: no purchase-return-linked refund or payable settlement is recorded.",
                Items = returns.Select(r => new
                {
                    ReturnNo = r.ReturnNo,
                    ReturnDate = r.ReturnDate,
                    SupplierId = r.SupplierId,
                    ReturnDocumentAmount = r.TotalAmount,
                    Status = r.Status
                }).ToList()
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        public async Task<byte[]> GeneratePaymentRegisterReportAsync(int? customerId, int? supplierId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            var inclusiveToDate = GetInclusivePaymentRangeEnd(toDate);
            if (fromDate > inclusiveToDate)
            {
                throw new ArgumentException("The start date must be on or before the end date.", nameof(toDate));
            }

            var matchingPayments = (await _paymentRepo
                    .GetByDateRangeAsync(fromDate, inclusiveToDate, cancellationToken)
                    .ConfigureAwait(false))
                .Where(payment => (!customerId.HasValue || payment.CustomerId == customerId.Value)
                    && (!supplierId.HasValue || payment.SupplierId == supplierId.Value))
                .OrderBy(payment => payment.PaymentDate)
                .ThenBy(payment => payment.Id)
                .ToList();

            var postedPayments = matchingPayments.Where(IsPostedPayment).ToList();
            var reversalEntries = matchingPayments.Where(IsReversalEntry).ToList();
            var pendingPayments = matchingPayments.Where(IsPendingPayment).ToList();
            var customerPostedAmount = postedPayments
                .Where(IsCustomerPayment)
                .Sum(payment => payment.Amount);
            var supplierPostedAmount = postedPayments
                .Where(IsSupplierPayment)
                .Sum(payment => payment.Amount);
            var customerReversalCashEffect = reversalEntries
                .Where(IsCustomerPayment)
                .Sum(payment => payment.Amount);
            var supplierReversalCashEffect = reversalEntries
                .Where(IsSupplierPayment)
                .Sum(payment => -payment.Amount);
            var customerPendingAmount = pendingPayments
                .Where(IsCustomerPayment)
                .Sum(payment => payment.Amount);
            var supplierPendingAmount = pendingPayments
                .Where(IsSupplierPayment)
                .Sum(payment => payment.Amount);

            var reportData = new
            {
                ReportTitle = "Payment Register Report",
                FromDate = fromDate,
                ToDate = toDate,
                DateRangeEndMeaning = toDate.TimeOfDay == TimeSpan.Zero
                    ? "The full end calendar date is included."
                    : "The exact end timestamp is included.",
                CustomerId = customerId,
                SupplierId = supplierId,
                TotalPayments = matchingPayments.Count,
                TotalPaymentsMeaning = "Count of all matching payment ledger entries, including pending and reversal entries.",
                PostedPaymentCount = postedPayments.Count,
                CustomerPostedAmount = customerPostedAmount,
                CustomerPostedAmountMeaning = "Cleared/Completed customer receipts; amounts are positive cash inflows.",
                SupplierPostedAmount = supplierPostedAmount,
                SupplierPostedAmountMeaning = "Cleared/Completed supplier disbursements; amounts are positive outflow magnitudes.",
                ReversalEntryCount = reversalEntries.Count,
                CustomerReversalCashEffect = customerReversalCashEffect,
                CustomerReversalCashEffectMeaning = "Negative values reduce customer cash receipts.",
                SupplierReversalCashEffect = supplierReversalCashEffect,
                SupplierReversalCashEffectMeaning = "Positive values increase cash by reversing supplier disbursements.",
                PendingPaymentCount = pendingPayments.Count,
                CustomerPendingAmount = customerPendingAmount,
                SupplierPendingAmount = supplierPendingAmount,
                NetCashMovement = customerPostedAmount
                    + customerReversalCashEffect
                    - supplierPostedAmount
                    + supplierReversalCashEffect,
                NetCashMovementMeaning = "Customer posted receipts plus customer reversal cash effects, minus supplier posted disbursements, plus supplier reversal cash effects dated in the selected period. Positive means net cash inflow; negative means net cash outflow. Pending and other statuses are excluded; only Customer and Supplier payment types are included.",
                Entries = matchingPayments.Select(payment => new
                {
                    PaymentId = payment.Id,
                    payment.PaymentNo,
                    payment.PaymentDate,
                    payment.PaymentType,
                    payment.CustomerId,
                    payment.SupplierId,
                    payment.SaleId,
                    payment.PurchaseId,
                    payment.Amount,
                    payment.Method,
                    payment.ReferenceNo,
                    payment.Status
                }).ToList()
            };

            await _auditService.LogAsync(
                nameof(PurchaseReportService),
                0,
                "GeneratePaymentRegisterReport",
                null,
                null,
                1,
                "System",
                $"Generated payment register report from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}",
                cancellationToken).ConfigureAwait(false);

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        private static bool IsPostedPayment(Payment payment) =>
            payment.Amount > 0m
            && (string.Equals(payment.Status, "Cleared", StringComparison.OrdinalIgnoreCase)
                || string.Equals(payment.Status, "Completed", StringComparison.OrdinalIgnoreCase));

        private static bool IsReversalEntry(Payment payment) =>
            payment.Amount < 0m
            && string.Equals(payment.Status, "Reversed", StringComparison.OrdinalIgnoreCase);

        private static bool IsPendingPayment(Payment payment) =>
            payment.Amount > 0m
            && string.Equals(payment.Status, "Pending", StringComparison.OrdinalIgnoreCase);

        private static bool IsCustomerPayment(Payment payment) =>
            string.Equals(payment.PaymentType, "Customer", StringComparison.OrdinalIgnoreCase);

        private static bool IsSupplierPayment(Payment payment) =>
            string.Equals(payment.PaymentType, "Supplier", StringComparison.OrdinalIgnoreCase);

        public async Task<byte[]> GenerateExpenseSummaryReportAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            await _auditService.LogAsync(nameof(PurchaseReportService), 0, "GenerateExpenseSummaryReport", null, null, 1, "System", $"Generated expense summary report from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}", cancellationToken).ConfigureAwait(false);

            var reportData = new
            {
                ReportTitle = "Expense Summary Report",
                FromDate = fromDate,
                ToDate = toDate,
                TotalExpenses = 0,
                TotalAmount = 0m,
                ByCategory = new List<object>()
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }
    }
}
