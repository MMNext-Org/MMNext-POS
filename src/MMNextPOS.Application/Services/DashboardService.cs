using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Service for managing dashboard widgets and dashboard data retrieval.
    /// </summary>
    public class DashboardService : IDashboardService
    {
        private readonly IRepository<DashboardWidget> _widgetRepo;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IAuditService _auditService;
        private readonly ISaleRepository _saleRepository;
        private readonly IProductRepository _productRepository;
        private readonly IOutstandingService _outstandingService;
        private readonly IUserSession _userSession;

        public DashboardService(
            IRepository<DashboardWidget> widgetRepo,
            IUnitOfWork unitOfWork,
            IAuditService auditService,
            ISaleRepository saleRepository,
            IProductRepository productRepository,
            IOutstandingService outstandingService,
            IUserSession userSession)
        {
            _widgetRepo = widgetRepo ?? throw new ArgumentNullException(nameof(widgetRepo));
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
            _saleRepository = saleRepository ?? throw new ArgumentNullException(nameof(saleRepository));
            _productRepository = productRepository ?? throw new ArgumentNullException(nameof(productRepository));
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
        }

        public async Task<DashboardWidget?> GetWidgetAsync(int id, CancellationToken cancellationToken = default)
        {
            return await _widgetRepo.GetByIdAsync(id, cancellationToken);
        }

        /// <summary>
        /// Returns recent sales for an authorized scope. Admins may request one location or all locations;
        /// Managers are always restricted to their assigned positive location.
        /// </summary>
        public async Task<IReadOnlyList<Sale>> GetRecentSalesAsync(
            int maxRecords = 20,
            int? locationId = null,
            CancellationToken cancellationToken = default)
        {
            var effectiveLocationId = GetAuthorizedRecentSalesLocation(locationId);
            var safeMaxRecords = Math.Max(0, maxRecords);
            if (safeMaxRecords == 0)
            {
                return Array.Empty<Sale>();
            }

            var sales = await _saleRepository.GetRecentAsync(safeMaxRecords, effectiveLocationId, cancellationToken);
            return sales.Take(safeMaxRecords).ToList();
        }

        private int? GetAuthorizedRecentSalesLocation(int? requestedLocationId)
        {
            if (!_userSession.IsAuthenticated || _userSession.CurrentUser == null)
            {
                throw new UnauthorizedAccessException("Sign in before viewing recent sales.");
            }

            if (_userSession.Roles.Any(role =>
                role.IsActive && !role.IsDeleted &&
                string.Equals(role.Code, "Admin", StringComparison.OrdinalIgnoreCase)))
            {
                if (requestedLocationId.HasValue && requestedLocationId.Value <= 0)
                {
                    throw new UnauthorizedAccessException("The requested location must be a positive location ID.");
                }

                return requestedLocationId;
            }

            if (!_userSession.Roles.Any(role =>
                role.IsActive && !role.IsDeleted &&
                string.Equals(role.Code, "Manager", StringComparison.OrdinalIgnoreCase)))
            {
                throw new UnauthorizedAccessException("Only Admin or Manager users may view recent sales.");
            }

            var assignedLocationId = _userSession.CurrentUser.LocationId;
            if (!assignedLocationId.HasValue || assignedLocationId.Value <= 0)
            {
                throw new UnauthorizedAccessException("Your account needs an assigned location to view recent sales.");
            }

            if (requestedLocationId.HasValue && requestedLocationId.Value != assignedLocationId.Value)
            {
                throw new UnauthorizedAccessException("Managers may only view recent sales for their assigned location.");
            }

            return assignedLocationId.Value;
        }

        private async Task<object?> GetDataSourceValue(string dataSource, string dataSourceMethod, int maxRecords, int? locationId, CancellationToken cancellationToken = default)
        {
            if (dataSource == "Sales" && dataSourceMethod == "GetTodayTotal")
            {
                // Get today's total sales amount.
                return await _saleRepository.GetTodayTotalAsync(locationId, cancellationToken);
            }

            if (dataSource == "Sales" && dataSourceMethod == "GetTopSellingProducts")
            {
                var safeMaxRecords = Math.Max(0, maxRecords);
                if (safeMaxRecords == 0)
                {
                    return Array.Empty<TopProductSummary>();
                }

                // The default widget is configured for Last30Days; use a rolling UTC window and net completed returns.
                var toDateExclusiveUtc = DateTime.UtcNow;
                var fromDateInclusiveUtc = toDateExclusiveUtc.AddDays(-30);
                var products = await _saleRepository.GetTopSellingProductsAsync(
                    fromDateInclusiveUtc,
                    toDateExclusiveUtc,
                    locationId,
                    safeMaxRecords,
                    cancellationToken);
                return products.Take(safeMaxRecords).ToList();
            }

            if (dataSource == "Sales" && dataSourceMethod == "GetRecentSales")
            {
                return await GetRecentSalesAsync(maxRecords, locationId, cancellationToken);
            }

            if (dataSource == "Inventory" && dataSourceMethod == "GetLowStockItems")
            {
                var safeMaxRecords = Math.Max(0, maxRecords);
                if (safeMaxRecords == 0)
                {
                    return Array.Empty<Product>();
                }

                var products = await _productRepository.GetLowStockProductsAsync(
                    cancellationToken,
                    maxRecords: safeMaxRecords);
                return products.Take(safeMaxRecords).ToList();
            }

            if (dataSource == "Outstanding" && dataSourceMethod == "GetTotalOutstanding")
            {
                // Customer outstanding records have no location attribution; this is the current company-wide signed ledger balance.
                var outstanding = await _outstandingService.GetAllCustomerOutstandingAsync(cancellationToken);
                return outstanding.Where(entry => !entry.IsDeleted).Sum(entry => entry.Balance);
            }

            return null;
        }

        public async Task<IReadOnlyList<DashboardWidget>> GetActiveWidgetsAsync(int? userId = null, int? locationId = null, CancellationToken cancellationToken = default)
        {
            var all = await _widgetRepo.GetAllAsync(cancellationToken);
            var filtered = all
                .Where(w => !w.IsDeleted && w.IsEnabled && w.IsVisible);

            if (userId.HasValue)
                filtered = filtered.Where(w => w.UserId == null || w.UserId == userId.Value);

            if (locationId.HasValue)
                filtered = filtered.Where(w => w.LocationId == null || w.LocationId == locationId.Value);

            // Fetch data for widgets that have a supported data source.
            var widgetsWithData = new List<DashboardWidget>();
            foreach (var widget in filtered.OrderBy(w => w.DisplayOrder))
            {
                if ((widget.DataSource == "Sales" && widget.DataSourceMethod == "GetTodayTotal") ||
                    (widget.DataSource == "Sales" && widget.DataSourceMethod == "GetTopSellingProducts") ||
                    (widget.DataSource == "Sales" && widget.DataSourceMethod == "GetRecentSales") ||
                    (widget.DataSource == "Inventory" && widget.DataSourceMethod == "GetLowStockItems") ||
                    (widget.DataSource == "Outstanding" && widget.DataSourceMethod == "GetTotalOutstanding"))
                {
                    var effectiveLocationId = locationId ?? widget.LocationId;
                    widget.Value = await GetDataSourceValue(widget.DataSource, widget.DataSourceMethod, widget.MaxRecords, effectiveLocationId, cancellationToken);
                }

                widgetsWithData.Add(widget);
            }

            return widgetsWithData;
        }

        private async Task RollbackPreservingOriginalFailureAsync(Exception failure)
        {
            try
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception rollbackFailure)
            {
                failure.Data["RollbackFailure"] = rollbackFailure;
            }
        }

        public async Task<DashboardWidget> CreateWidgetAsync(DashboardWidget widget, int userId, CancellationToken cancellationToken = default)
        {
            await _unitOfWork.BeginTransactionAsync(cancellationToken);

            try
            {
                widget.CreatedAt = DateTime.UtcNow;
                widget.CreatedBy = userId;

                var created = await _widgetRepo.AddAsync(widget, cancellationToken);

                await _auditService.LogAsync(
                    nameof(DashboardWidget), created.Id,
                    "Create",
                    null,
                    new { widget.Name, widget.WidgetType, widget.DataSource, widget.DisplayOrder },
                    userId,
                    "System",
                    $"Dashboard widget created: {widget.Name}",
                    cancellationToken);

                await _unitOfWork.CommitAsync(cancellationToken);
                return created;
            }
            catch (Exception failure)
            {
                await RollbackPreservingOriginalFailureAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        public async Task<DashboardWidget> UpdateWidgetAsync(DashboardWidget widget, int userId, CancellationToken cancellationToken = default)
        {
            await _unitOfWork.BeginTransactionAsync(cancellationToken);

            try
            {
                var existing = await _widgetRepo.GetByIdAsync(widget.Id, cancellationToken);
                if (existing == null)
                    throw new InvalidOperationException($"Widget {widget.Id} not found.");

                var oldValues = new
                {
                    existing.Name,
                    existing.WidgetType,
                    existing.DataSource,
                    existing.IsVisible,
                    existing.DisplayOrder
                };

                widget.UpdatedAt = DateTime.UtcNow;
                widget.UpdatedBy = userId;

                await _widgetRepo.UpdateAsync(widget, cancellationToken);

                await _auditService.LogAsync(
                    nameof(DashboardWidget), widget.Id,
                    "Update",
                    oldValues,
                    widget,
                    userId,
                    "System",
                    $"Dashboard widget updated: {widget.Name}",
                    cancellationToken);

                await _unitOfWork.CommitAsync(cancellationToken);
                return widget;
            }
            catch (Exception failure)
            {
                await RollbackPreservingOriginalFailureAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        public async Task DeleteWidgetAsync(int id, int userId, CancellationToken cancellationToken = default)
        {
            await _unitOfWork.BeginTransactionAsync(cancellationToken);

            try
            {
                var widget = await _widgetRepo.GetByIdAsync(id, cancellationToken);
                if (widget == null)
                    throw new KeyNotFoundException($"Widget {id} not found.");

                await _widgetRepo.DeleteAsync(id, cancellationToken);

                await _auditService.LogAsync(
                    nameof(DashboardWidget), id,
                    "Delete",
                    new { widget.Name, widget.WidgetType },
                    null,
                    userId,
                    "System",
                    $"Dashboard widget deleted: {widget.Name}",
                    cancellationToken);

                await _unitOfWork.CommitAsync(cancellationToken);
            }
            catch (Exception failure)
            {
                await RollbackPreservingOriginalFailureAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        public async Task RefreshWidgetAsync(int widgetId, int userId, CancellationToken cancellationToken = default)
        {
            await _unitOfWork.BeginTransactionAsync(cancellationToken);

            try
            {
                var widget = await _widgetRepo.GetByIdAsync(widgetId, cancellationToken);
                if (widget == null)
                    throw new KeyNotFoundException($"Widget {widgetId} not found.");

                widget.LastRefreshedAt = DateTime.UtcNow;
                widget.RefreshCount++;
                widget.UpdatedAt = DateTime.UtcNow;
                widget.UpdatedBy = userId;

                await _widgetRepo.UpdateAsync(widget, cancellationToken);

                await _unitOfWork.CommitAsync(cancellationToken);
            }
            catch (Exception failure)
            {
                await RollbackPreservingOriginalFailureAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        public async Task<IReadOnlyList<DashboardWidget>> ReorderWidgetsAsync(Dictionary<int, int> newOrders, int userId, CancellationToken cancellationToken = default)
        {
            await _unitOfWork.BeginTransactionAsync(cancellationToken);

            try
            {
                var updatedWidgets = new List<DashboardWidget>();

                foreach (var kvp in newOrders)
                {
                    var widget = await _widgetRepo.GetByIdAsync(kvp.Key, cancellationToken);
                    if (widget != null)
                    {
                        widget.DisplayOrder = kvp.Value;
                        widget.UpdatedAt = DateTime.UtcNow;
                        widget.UpdatedBy = userId;
                        await _widgetRepo.UpdateAsync(widget, cancellationToken);
                        updatedWidgets.Add(widget);
                    }
                }

                await _unitOfWork.CommitAsync(cancellationToken);
                return updatedWidgets;
            }
            catch (Exception failure)
            {
                await RollbackPreservingOriginalFailureAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        /// <summary>
        /// Gets default dashboard widgets for a new user (system defaults).
        /// </summary>
        public static List<DashboardWidget> GetDefaultWidgets()
        {
            return new List<DashboardWidget>
            {
                new DashboardWidget
                {
                    Name = "Today's Sales",
                    DisplayName = "Today's Sales",
                    WidgetType = "KPI",
                    DataSource = "Sales",
                    DataSourceMethod = "GetTodayTotal",
                    Size = "Medium",
                    DisplayOrder = 1,
                    IsDefault = true,
                    IsEnabled = true
                },
                new DashboardWidget
                {
                    Name = "Top Products",
                    DisplayName = "Top Selling Products",
                    WidgetType = "List",
                    DataSource = "Sales",
                    DataSourceMethod = "GetTopSellingProducts",
                    Size = "Medium",
                    DisplayOrder = 2,
                    IsDefault = true,
                    IsEnabled = true,
                    MaxRecords = 10
                },
                new DashboardWidget
                {
                    Name = "Low Stock Alert",
                    DisplayName = "Low Stock Items",
                    WidgetType = "List",
                    DataSource = "Inventory",
                    DataSourceMethod = "GetLowStockItems",
                    Size = "Medium",
                    DisplayOrder = 3,
                    IsDefault = true,
                    IsEnabled = true
                },
                new DashboardWidget
                {
                    Name = "Outstanding Balance",
                    DisplayName = "Outstanding Balances",
                    WidgetType = "KPI",
                    DataSource = "Outstanding",
                    DataSourceMethod = "GetTotalOutstanding",
                    Size = "Medium",
                    DisplayOrder = 4,
                    IsDefault = true,
                    IsEnabled = true
                },
                new DashboardWidget
                {
                    Name = "Recent Sales",
                    DisplayName = "Recent Sales",
                    WidgetType = "List",
                    DataSource = "Sales",
                    DataSourceMethod = "GetRecentSales",
                    Size = "Large",
                    DisplayOrder = 5,
                    IsDefault = true,
                    IsEnabled = true,
                    MaxRecords = 20
                }
            };
        }
    }
}
