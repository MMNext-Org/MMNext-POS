using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class InventoryService : IInventoryService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IStockMovementRepository _stockMovementRepo;
        private readonly IStockMovementDetailRepository _stockMovementDetailRepo;
        private readonly IAssemblyRepository _assemblyRepo;
        private readonly IAssemblyDetailRepository _assemblyDetailRepo;
        private readonly IProductRepository _productRepo;
        private readonly IStockTransferRepository _stockTransferRepo;
        private readonly IStockTransferDetailRepository _stockTransferDetailRepo;
        private readonly IAuditService _auditService;

        public InventoryService(
            IStockMovementRepository stockMovementRepo,
            IStockMovementDetailRepository stockMovementDetailRepo,
            IAssemblyRepository assemblyRepo,
            IAssemblyDetailRepository assemblyDetailRepo,
            IProductRepository productRepo,
            IStockTransferRepository stockTransferRepo,
            IStockTransferDetailRepository stockTransferDetailRepo,
            IAuditService auditService,
            IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            _stockMovementRepo = stockMovementRepo ?? throw new ArgumentNullException(nameof(stockMovementRepo));
            _stockMovementDetailRepo = stockMovementDetailRepo ?? throw new ArgumentNullException(nameof(stockMovementDetailRepo));
            _assemblyRepo = assemblyRepo ?? throw new ArgumentNullException(nameof(assemblyRepo));
            _assemblyDetailRepo = assemblyDetailRepo ?? throw new ArgumentNullException(nameof(assemblyDetailRepo));
            _productRepo = productRepo ?? throw new ArgumentNullException(nameof(productRepo));
            _stockTransferRepo = stockTransferRepo ?? throw new ArgumentNullException(nameof(stockTransferRepo));
            _stockTransferDetailRepo = stockTransferDetailRepo ?? throw new ArgumentNullException(nameof(stockTransferDetailRepo));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
        }

        // Stock Movement
        public Task<StockMovement?> GetStockMovementByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return _stockMovementRepo.GetByIdAsync(id, cancellationToken);
        }

        public async Task<IReadOnlyList<StockMovement>> GetStockMovementsAsync(int? locationId = null, string? movementType = null, CancellationToken cancellationToken = default)
        {
            var all = await _stockMovementRepo.GetAllAsync(cancellationToken);
            var result = all.AsQueryable();

            if (locationId.HasValue)
                result = result.Where(m => m.LocationId == locationId.Value);
            if (!string.IsNullOrEmpty(movementType))
                result = result.Where(m => m.MovementType == movementType);

            return result.OrderByDescending(m => m.MovementDate).ToList();
        }

        public async Task<PagedResult<StockMovement>> GetStockMovementsPageAsync(int page, int pageSize, int? locationId = null, string? movementType = null, CancellationToken cancellationToken = default)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 20;

            var movements = await GetStockMovementsAsync(locationId, movementType, cancellationToken).ConfigureAwait(false);
            var offset = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);

            return new PagedResult<StockMovement>
            {
                Items = movements.Skip(offset).Take(pageSize).ToList(),
                TotalCount = movements.Count,
                Page = page,
                PageSize = pageSize
            };
        }

        public async Task<StockMovement> AddStockMovementAsync(StockMovement movement, IEnumerable<StockMovementDetail> details, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(movement);
            ArgumentNullException.ThrowIfNull(details);
            var movementDetails = details.ToList();
            EnsureMovementIsNotSourceManaged(movement.MovementType, "create");
            EnsureMovementStockEffectIsSupported(movement.MovementType, "create");
            EnsureMovementDetailQuantitiesAreValid(movement.MovementType, movementDetails);

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var result = await _stockMovementRepo.AddAsync(movement, cancellationToken).ConfigureAwait(false);
                var stockDeltas = new Dictionary<int, long>();
                foreach (var detail in movementDetails)
                {
                    detail.StockMovementId = result.Id;
                    await _stockMovementDetailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
                    AddMovementStockDelta(stockDeltas, detail.ProductId, GetMovementStockDelta(movement.MovementType, detail.Quantity));
                }

                await ApplyStockDeltasAsync(stockDeltas, $"{movement.MovementType} - {movement.MovementNo}", cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(
                    nameof(StockMovement), result.Id, "Create", null, result, 1, "System",
                    $"Created stock movement {result.MovementNo}", cancellationToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return result;
            }
            catch (Exception failure)
            {
                await RollbackAfterFailureAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        public async Task UpdateStockMovementAsync(StockMovement movement, IEnumerable<StockMovementDetail> details, CancellationToken cancellationToken = default)
        {
            var replacementDetails = details.ToList();
            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var existing = await _stockMovementRepo.GetByIdForUpdateAsync(movement.Id, cancellationToken).ConfigureAwait(false);
                if (existing == null)
                {
                    throw new KeyNotFoundException($"Stock movement {movement.Id} not found.");
                }

                EnsureMovementIsNotSourceManaged(existing.MovementType, "update");
                EnsureMovementIsNotSourceManaged(movement.MovementType, "update");
                EnsureMovementStockEffectIsSupported(existing.MovementType, "update");
                EnsureMovementStockEffectIsSupported(movement.MovementType, "update");
                EnsureMovementDetailQuantitiesAreValid(movement.MovementType, replacementDetails);

                var existingDetails = await _stockMovementDetailRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
                var movementDetails = existingDetails.Where(d => d.StockMovementId == movement.Id).ToList();
                var stockDeltas = new Dictionary<int, long>();
                foreach (var detail in movementDetails)
                {
                    AddMovementStockDelta(stockDeltas, detail.ProductId, -GetMovementStockDelta(existing.MovementType, detail.Quantity));
                }

                foreach (var detail in replacementDetails)
                {
                    AddMovementStockDelta(stockDeltas, detail.ProductId, GetMovementStockDelta(movement.MovementType, detail.Quantity));
                }

                foreach (var (productId, delta) in stockDeltas.OrderBy(entry => entry.Key))
                {
                    if (delta == 0)
                        continue;

                    await _productRepo.AdjustStockAsync(
                        productId,
                        checked((int)delta),
                        $"Stock movement update {movement.MovementNo}",
                        1,
                        cancellationToken).ConfigureAwait(false);
                }

                await _stockMovementRepo.UpdateAsync(movement, cancellationToken).ConfigureAwait(false);
                foreach (var detail in movementDetails)
                {
                    await _stockMovementDetailRepo.DeleteAsync(detail.Id, cancellationToken).ConfigureAwait(false);
                }

                foreach (var detail in replacementDetails)
                {
                    detail.StockMovementId = movement.Id;
                    await _stockMovementDetailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
                }

                await _auditService.LogRequiredAsync(nameof(StockMovement), movement.Id, "Update", existing, movement, 1, "System", $"Updated stock movement {movement.MovementNo}", cancellationToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                try
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception rollbackFailure)
                {
                    failure.Data["TransactionRollbackFailure"] = rollbackFailure;
                }

                throw;
            }
        }

        public async Task DeleteStockMovementAsync(int id, CancellationToken cancellationToken = default)
        {
            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var existing = await _stockMovementRepo.GetByIdForUpdateAsync(id, cancellationToken).ConfigureAwait(false);
                if (existing == null)
                {
                    throw new KeyNotFoundException($"Stock movement {id} not found.");
                }

                EnsureMovementIsNotSourceManaged(existing.MovementType, "delete");
                EnsureMovementStockEffectIsSupported(existing.MovementType, "delete");
                var allDetails = await _stockMovementDetailRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
                var movementDetails = allDetails.Where(detail => detail.StockMovementId == id).ToList();
                var stockDeltas = new Dictionary<int, long>();
                foreach (var detail in movementDetails)
                {
                    AddMovementStockDelta(stockDeltas, detail.ProductId, -GetMovementStockDelta(existing.MovementType, detail.Quantity));
                }

                foreach (var (productId, delta) in stockDeltas.OrderBy(entry => entry.Key))
                {
                    if (delta == 0)
                        continue;

                    await _productRepo.AdjustStockAsync(
                        productId,
                        checked((int)delta),
                        $"Stock movement delete {existing.MovementNo}",
                        1,
                        cancellationToken).ConfigureAwait(false);
                }

                foreach (var detail in movementDetails)
                {
                    await _stockMovementDetailRepo.DeleteAsync(detail.Id, cancellationToken).ConfigureAwait(false);
                }

                await _stockMovementRepo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(
                    nameof(StockMovement),
                    id,
                    "Delete",
                    existing,
                    null,
                    1,
                    "System",
                    $"Deleted stock movement {existing?.MovementNo ?? id.ToString()}",
                    cancellationToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                try
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception rollbackFailure)
                {
                    failure.Data["TransactionRollbackFailure"] = rollbackFailure;
                }

                throw;
            }
        }

        // Stock Movement Details
        public async Task<IReadOnlyList<StockMovementDetail>> GetStockMovementDetailsAsync(int stockMovementId, CancellationToken cancellationToken = default)
        {
            var all = await _stockMovementDetailRepo.GetAllAsync(cancellationToken);
            return all.Where(d => d.StockMovementId == stockMovementId).ToList();
        }

        public async Task<StockMovementDetail> AddStockMovementDetailAsync(StockMovementDetail detail, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(detail);
            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var movement = await GetMovementForDetailMutationAsync(detail.StockMovementId, "create", cancellationToken).ConfigureAwait(false);
                EnsureMovementDetailQuantitiesAreValid(movement.MovementType, new[] { detail });

                var result = await _stockMovementDetailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
                var stockDeltas = new Dictionary<int, long>();
                AddMovementStockDelta(stockDeltas, result.ProductId, GetMovementStockDelta(movement.MovementType, result.Quantity));
                await ApplyStockDeltasAsync(stockDeltas, $"{movement.MovementType} - {movement.MovementNo}", cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(
                    nameof(StockMovementDetail), result.Id, "Create", null, result, 1, "System",
                    "Created stock movement detail", cancellationToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return result;
            }
            catch (Exception failure)
            {
                await RollbackAfterFailureAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        public async Task UpdateStockMovementDetailAsync(StockMovementDetail detail, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(detail);
            var detailReference = await _stockMovementDetailRepo.GetByIdAsync(detail.Id, cancellationToken).ConfigureAwait(false)
                ?? throw new KeyNotFoundException($"Stock movement detail {detail.Id} not found.");
            if (detail.StockMovementId != detailReference.StockMovementId)
                throw new InvalidOperationException("A stock movement detail cannot be moved to a different parent movement.");

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var movement = await GetMovementForDetailMutationAsync(detailReference.StockMovementId, "update", cancellationToken).ConfigureAwait(false);
                var existing = await _stockMovementDetailRepo.GetByIdForUpdateAsync(detail.Id, cancellationToken).ConfigureAwait(false)
                    ?? throw new KeyNotFoundException($"Stock movement detail {detail.Id} not found.");
                if (existing.StockMovementId != movement.Id || detail.StockMovementId != movement.Id)
                    throw new InvalidOperationException("The stock movement detail parent changed while the update was starting.");

                EnsureMovementDetailQuantitiesAreValid(movement.MovementType, new[] { detail });
                var stockDeltas = new Dictionary<int, long>();
                AddMovementStockDelta(stockDeltas, existing.ProductId, -GetMovementStockDelta(movement.MovementType, existing.Quantity));
                AddMovementStockDelta(stockDeltas, detail.ProductId, GetMovementStockDelta(movement.MovementType, detail.Quantity));
                await ApplyStockDeltasAsync(stockDeltas, $"Stock movement detail update {movement.MovementNo}", cancellationToken).ConfigureAwait(false);
                await _stockMovementDetailRepo.UpdateAsync(detail, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(
                    nameof(StockMovementDetail), detail.Id, "Update", existing, detail, 1, "System",
                    "Updated stock movement detail", cancellationToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                await RollbackAfterFailureAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        public async Task DeleteStockMovementDetailAsync(int id, CancellationToken cancellationToken = default)
        {
            var detailReference = await _stockMovementDetailRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
                ?? throw new KeyNotFoundException($"Stock movement detail {id} not found.");

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var movement = await GetMovementForDetailMutationAsync(detailReference.StockMovementId, "delete", cancellationToken).ConfigureAwait(false);
                var existing = await _stockMovementDetailRepo.GetByIdForUpdateAsync(id, cancellationToken).ConfigureAwait(false)
                    ?? throw new KeyNotFoundException($"Stock movement detail {id} not found.");
                if (existing.StockMovementId != movement.Id)
                    throw new InvalidOperationException("The stock movement detail parent changed while the delete was starting.");

                var stockDeltas = new Dictionary<int, long>();
                AddMovementStockDelta(stockDeltas, existing.ProductId, -GetMovementStockDelta(movement.MovementType, existing.Quantity));
                await ApplyStockDeltasAsync(stockDeltas, $"Stock movement detail delete {movement.MovementNo}", cancellationToken).ConfigureAwait(false);
                await _stockMovementDetailRepo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(
                    nameof(StockMovementDetail), id, "Delete", existing, null, 1, "System",
                    $"Deleted stock movement detail {id}", cancellationToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                await RollbackAfterFailureAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        // Assembly (BOM)
        public Task<Assembly?> GetAssemblyByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return _assemblyRepo.GetByIdAsync(id, cancellationToken);
        }

        public Task<IReadOnlyList<Assembly>> GetAssembliesAsync(CancellationToken cancellationToken = default)
        {
            return _assemblyRepo.GetAllAsync(cancellationToken);
        }

        public async Task<Assembly> AddAssemblyAsync(Assembly assembly, IEnumerable<AssemblyDetail> details, CancellationToken cancellationToken = default)
        {
            var result = await _assemblyRepo.AddAsync(assembly, cancellationToken).ConfigureAwait(false);

            foreach (var detail in details)
            {
                detail.AssemblyId = result.Id;
                await _assemblyDetailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
            }

            await _auditService.LogAsync(nameof(Assembly), result.Id, "Create", null, assembly, 1, "System", $"Created assembly {result.AssemblyNo}", cancellationToken).ConfigureAwait(false);
            return result;
        }

        public async Task UpdateAssemblyAsync(Assembly assembly, IEnumerable<AssemblyDetail> details, CancellationToken cancellationToken = default)
        {
            var existing = await _assemblyRepo.GetByIdAsync(assembly.Id, cancellationToken).ConfigureAwait(false);
            await _assemblyRepo.UpdateAsync(assembly, cancellationToken).ConfigureAwait(false);

            var existingDetails = await _assemblyDetailRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var assemblyDetails = existingDetails.Where(d => d.AssemblyId == assembly.Id).ToList();
            foreach (var detail in assemblyDetails)
            {
                await _assemblyDetailRepo.DeleteAsync(detail.Id, cancellationToken).ConfigureAwait(false);
            }

            foreach (var detail in details)
            {
                detail.AssemblyId = assembly.Id;
                await _assemblyDetailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
            }

            await _auditService.LogAsync(nameof(Assembly), assembly.Id, "Update", null, assembly, 1, "System", $"Updated assembly {assembly.AssemblyNo}", cancellationToken).ConfigureAwait(false);
        }

        public async Task DeleteAssemblyAsync(int id, CancellationToken cancellationToken = default)
        {
            var existing = await _assemblyRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
            await _assemblyRepo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(Assembly), id, "Delete", null, null, 1, "System", $"Deleted assembly {existing?.AssemblyNo ?? id.ToString()}", cancellationToken).ConfigureAwait(false);
        }

        // Assembly Details
        public async Task<IReadOnlyList<AssemblyDetail>> GetAssemblyDetailsAsync(int assemblyId, CancellationToken cancellationToken = default)
        {
            var all = await _assemblyDetailRepo.GetAllAsync(cancellationToken);
            return all.Where(d => d.AssemblyId == assemblyId).ToList();
        }

        public async Task<AssemblyDetail> AddAssemblyDetailAsync(AssemblyDetail detail, CancellationToken cancellationToken = default)
        {
            var result = await _assemblyDetailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(AssemblyDetail), result.Id, "Create", null, result, 1, "System", $"Created assembly detail", cancellationToken).ConfigureAwait(false);
            return result;
        }

        public async Task UpdateAssemblyDetailAsync(AssemblyDetail detail, CancellationToken cancellationToken = default)
        {
            var existing = await _assemblyDetailRepo.GetByIdAsync(detail.Id, cancellationToken).ConfigureAwait(false);
            await _assemblyDetailRepo.UpdateAsync(detail, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(AssemblyDetail), detail.Id, "Update", existing, detail, 1, "System", $"Updated assembly detail", cancellationToken).ConfigureAwait(false);
        }

        public async Task DeleteAssemblyDetailAsync(int id, CancellationToken cancellationToken = default)
        {
            var existing = await _assemblyDetailRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
            await _assemblyDetailRepo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(AssemblyDetail), id, "Delete", existing, null, 1, "System", $"Deleted assembly detail {existing?.Id ?? id}", cancellationToken).ConfigureAwait(false);
        }

        // Stock Transfers
        public Task<StockTransfer?> GetStockTransferByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return _stockTransferRepo.GetByIdAsync(id, cancellationToken);
        }

        public async Task<IReadOnlyList<StockTransfer>> GetStockTransfersAsync(int? fromLocationId = null, int? toLocationId = null, string? status = null, CancellationToken cancellationToken = default)
        {
            var all = await _stockTransferRepo.GetAllAsync(cancellationToken);
            var result = all.AsQueryable();

            if (fromLocationId.HasValue)
                result = result.Where(t => t.FromLocationId == fromLocationId.Value);
            if (toLocationId.HasValue)
                result = result.Where(t => t.ToLocationId == toLocationId.Value);
            if (!string.IsNullOrEmpty(status))
                result = result.Where(t => t.Status == status);

            return result.OrderByDescending(t => t.TransferDate).ToList();
        }

        public async Task<PagedResult<StockTransfer>> GetStockTransfersPageAsync(int page, int pageSize, int? fromLocationId = null, int? toLocationId = null, string? status = null, CancellationToken cancellationToken = default)
        {
            return await _stockTransferRepo.GetPageAsync(page, pageSize, cancellationToken);
        }

        public async Task<StockTransfer> AddStockTransferAsync(StockTransfer transfer, IEnumerable<StockTransferDetail> details, CancellationToken cancellationToken = default)
        {
            var result = await _stockTransferRepo.AddAsync(transfer, cancellationToken).ConfigureAwait(false);

            foreach (var detail in details)
            {
                detail.StockTransferId = result.Id;
                await _stockTransferDetailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
            }

            await _auditService.LogAsync(nameof(StockTransfer), result.Id, "Create", null, transfer, 1, "System", $"Created stock transfer {result.TransferNo}", cancellationToken).ConfigureAwait(false);
            return result;
        }

        public async Task UpdateStockTransferAsync(StockTransfer transfer, IEnumerable<StockTransferDetail> details, CancellationToken cancellationToken = default)
        {
            var existing = await _stockTransferRepo.GetByIdAsync(transfer.Id, cancellationToken).ConfigureAwait(false);
            await _stockTransferRepo.UpdateAsync(transfer, cancellationToken).ConfigureAwait(false);

            var existingDetails = await _stockTransferDetailRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var transferDetails = existingDetails.Where(d => d.StockTransferId == transfer.Id).ToList();
            foreach (var detail in transferDetails)
            {
                await _stockTransferDetailRepo.DeleteAsync(detail.Id, cancellationToken).ConfigureAwait(false);
            }

            foreach (var detail in details)
            {
                detail.StockTransferId = transfer.Id;
                await _stockTransferDetailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
            }

            await _auditService.LogAsync(nameof(StockTransfer), transfer.Id, "Update", null, transfer, 1, "System", $"Updated stock transfer {transfer.TransferNo}", cancellationToken).ConfigureAwait(false);
        }

        public async Task ReceiveStockTransferAsync(int transferId, int receivedByUserId, IEnumerable<(int detailId, int receivedQuantity, string? serialNumber)> receivedItems, CancellationToken cancellationToken = default)
        {
            var transfer = await _stockTransferRepo.GetByIdAsync(transferId, cancellationToken).ConfigureAwait(false);
            if (transfer == null)
                throw new KeyNotFoundException($"Stock transfer {transferId} not found");

            if (transfer.Status == "Received" || transfer.Status == "Cancelled")
                throw new InvalidOperationException($"Cannot receive transfer with status {transfer.Status}");

            transfer.Status = "Received";
            transfer.ReceivedDate = DateTime.UtcNow;
            transfer.ReceivedByUserId = receivedByUserId;
            await _stockTransferRepo.UpdateAsync(transfer, cancellationToken).ConfigureAwait(false);

            var details = await _stockTransferDetailRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var transferDetails = details.Where(d => d.StockTransferId == transferId).ToList();

            foreach (var item in receivedItems)
            {
                var detail = transferDetails.FirstOrDefault(d => d.Id == item.detailId);
                if (detail != null)
                {
                    detail.ReceivedQuantity = item.receivedQuantity;
                    if (!string.IsNullOrEmpty(item.serialNumber))
                    {
                        detail.SerialNumber = item.serialNumber;
                    }
                    await _stockTransferDetailRepo.UpdateAsync(detail, cancellationToken).ConfigureAwait(false);

                    await UpdateProductStockAtLocationAsync(detail.ProductId, transfer.ToLocationId, item.receivedQuantity, cancellationToken);
                }
            }

            var allReceived = transferDetails.All(d => d.ReceivedQuantity >= d.Quantity);
            if (allReceived)
            {
                transfer.Status = "Received";
            }
            else
            {
                transfer.Status = "PartiallyReceived";
            }
            await _stockTransferRepo.UpdateAsync(transfer, cancellationToken).ConfigureAwait(false);

            await _auditService.LogAsync(nameof(StockTransfer), transfer.Id, "Receive", null, transfer, 1, "System", $"Received stock transfer {transfer.TransferNo}", cancellationToken).ConfigureAwait(false);
        }

        // Serial Number Tracking
        public async Task<IReadOnlyList<StockMovementDetail>> GetSerialTrackedItemsAsync(int productId, int? locationId = null, CancellationToken cancellationToken = default)
        {
            var allDetails = await _stockMovementDetailRepo.GetAllAsync(cancellationToken);
            var result = allDetails.Where(d => d.ProductId == productId && !string.IsNullOrEmpty(d.SerialNumber)).ToList();

            if (locationId.HasValue)
            {
                var movementIds = result.Select(d => d.StockMovementId).ToList();
                var movements = await _stockMovementRepo.GetAllAsync(cancellationToken);
                var movementIdsWithLocation = movements.Where(m => m.LocationId == locationId && movementIds.Contains(m.Id)).Select(m => m.Id).ToList();
                result = result.Where(d => movementIdsWithLocation.Contains(d.StockMovementId)).ToList();
            }

            return result;
        }

        public async Task<StockMovementDetail?> GetSerialDetailAsync(string serialNumber, CancellationToken cancellationToken = default)
        {
            var allDetails = await _stockMovementDetailRepo.GetAllAsync(cancellationToken);
            return allDetails.FirstOrDefault(d => d.SerialNumber == serialNumber);
        }

        // Stock Validation & Queries
        public async Task<int> GetAvailableStockAsync(int productId, int? locationId = null, CancellationToken cancellationToken = default)
        {
            var product = await _productRepo.GetByIdAsync(productId, cancellationToken).ConfigureAwait(false);
            return product?.StockQuantity ?? 0;
        }

        public async Task<bool> HasSufficientStockAsync(int productId, int quantity, int? locationId = null, CancellationToken cancellationToken = default)
        {
            var available = await GetAvailableStockAsync(productId, locationId, cancellationToken);
            return available >= quantity;
        }

        public async Task<decimal> GetAverageCostAsync(int productId, CancellationToken cancellationToken = default)
        {
            var product = await _productRepo.GetByIdAsync(productId, cancellationToken).ConfigureAwait(false);
            return product?.Price ?? 0m;
        }

        // Private helper methods
        private static long GetMovementStockDelta(string? movementType, int quantity)
        {
            return movementType switch
            {
                "Receive" or "Purchase" or "Return" or "Adjust" => quantity,
                "Issue" or "Sale" or "Damaged" or "Lost" => -(long)quantity,
                _ => 0L
            };
        }

        private static void EnsureMovementDetailQuantitiesAreValid(
            string? movementType,
            IEnumerable<StockMovementDetail> details)
        {
            var isAdjustment = string.Equals(movementType, "Adjust", StringComparison.OrdinalIgnoreCase);
            foreach (var detail in details)
            {
                if (isAdjustment ? detail.Quantity == 0 : detail.Quantity <= 0)
                {
                    var requirement = isAdjustment ? "non-zero" : "positive";
                    throw new ArgumentOutOfRangeException(
                        nameof(details),
                        detail.Quantity,
                        $"Stock movement detail quantities must be {requirement} for {movementType} movements.");
                }
            }
        }

        private static void EnsureMovementIsNotSourceManaged(string? movementType, string operation)
        {
            if (string.Equals(movementType, "Sale", StringComparison.OrdinalIgnoreCase)
                || string.Equals(movementType, "Purchase", StringComparison.OrdinalIgnoreCase)
                || string.Equals(movementType, "Return", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Cannot {operation} source-managed stock movement type '{movementType}' through the generic inventory path; correct its source document instead.");
            }
        }

        private static void EnsureMovementStockEffectIsSupported(string? movementType, string operation)
        {
            if (movementType is "Receive" or "Purchase" or "Return" or "Adjust"
                or "Issue" or "Sale" or "Damaged" or "Lost")
            {
                return;
            }

            throw new InvalidOperationException(
                $"Cannot {operation} stock movement type '{movementType ?? "unknown"}' because no explicit product stock effect rule is defined.");
        }

        private static void AddMovementStockDelta(IDictionary<int, long> stockDeltas, int productId, long delta)
        {
            if (delta == 0)
                return;

            stockDeltas.TryGetValue(productId, out var currentDelta);
            stockDeltas[productId] = checked(currentDelta + delta);
        }

        private async Task<StockMovement> GetMovementForDetailMutationAsync(
            int stockMovementId,
            string operation,
            CancellationToken cancellationToken)
        {
            var movement = await _stockMovementRepo.GetByIdForUpdateAsync(stockMovementId, cancellationToken).ConfigureAwait(false)
                ?? throw new KeyNotFoundException($"Stock movement {stockMovementId} not found.");

            EnsureMovementIsNotSourceManaged(movement.MovementType, operation);
            EnsureMovementStockEffectIsSupported(movement.MovementType, operation);
            return movement;
        }

        private async Task ApplyStockDeltasAsync(
            IReadOnlyDictionary<int, long> stockDeltas,
            string reason,
            CancellationToken cancellationToken)
        {
            foreach (var (productId, delta) in stockDeltas.OrderBy(entry => entry.Key))
            {
                if (delta == 0)
                    continue;

                await _productRepo.AdjustStockAsync(
                    productId,
                    checked((int)delta),
                    reason,
                    1,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task RollbackAfterFailureAsync(Exception failure)
        {
            try
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception rollbackFailure)
            {
                failure.Data["TransactionRollbackFailure"] = rollbackFailure;
            }
        }

        private async Task UpdateProductStockAtLocationAsync(int productId, int locationId, int quantity, CancellationToken cancellationToken)
        {
            await _productRepo.AdjustStockAsync(productId, quantity,
                $"Stock Transfer Receive at Location {locationId}", 1, cancellationToken);
        }
    }
}
