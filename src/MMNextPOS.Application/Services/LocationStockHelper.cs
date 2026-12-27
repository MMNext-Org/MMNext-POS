using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Transition rules for per-location stock on top of the global
    /// Products.StockQuantity total:
    /// - Inbound moves (purchase, transfer-in, receive) always record
    ///   the location balance, creating the row when needed.
    /// - Outbound moves only enforce/adjust the location balance when
    ///   a row already exists (the product is tracked there); otherwise
    ///   the global total alone governs, so existing installs and
    ///   un-tracked locations keep working exactly as before.
    /// Callers run inside their UnitOfWork transaction, so a failed
    /// location adjustment rolls the whole operation back.
    /// </summary>
    internal static class LocationStockHelper
    {
        /// <summary>Inbound: create-or-increment the location balance.</summary>
        public static async Task AdjustInboundAsync(
            IProductLocationStockRepository? repo, int productId, int? locationId,
            int quantity, CancellationToken cancellationToken)
        {
            if (repo == null || locationId is not > 0 || quantity == 0)
                return;
            await repo.TryAdjustAsync(productId, locationId.Value, quantity, cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Outbound: decrement the location balance when tracked there.
        /// Returns false only when a tracked balance is insufficient.
        /// </summary>
        public static async Task<bool> TryAdjustOutboundAsync(
            IProductLocationStockRepository? repo, int productId, int? locationId,
            int quantity, CancellationToken cancellationToken)
        {
            if (repo == null || locationId is not > 0 || quantity == 0)
                return true;
            var tracked = await repo.GetQuantityAsync(productId, locationId.Value, cancellationToken)
                .ConfigureAwait(false);
            if (tracked == null)
                return true;
            return await repo.TryAdjustAsync(productId, locationId.Value, -quantity, cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Signed adjustment (manual movements): inbound rules for
        /// positive deltas, outbound rules for negative ones.
        /// Returns false when a tracked balance would go negative.
        /// </summary>
        public static async Task<bool> TryAdjustSignedAsync(
            IProductLocationStockRepository? repo, int productId, int? locationId,
            int delta, CancellationToken cancellationToken)
        {
            if (delta >= 0)
            {
                await AdjustInboundAsync(repo, productId, locationId, delta, cancellationToken)
                    .ConfigureAwait(false);
                return true;
            }
            return await TryAdjustOutboundAsync(repo, productId, locationId, -delta, cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
