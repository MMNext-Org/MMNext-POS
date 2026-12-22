# Offline Sync — Design (local outbox implemented, cloud endpoint pending)

Goal: the POS works fully offline (Myanmar connectivity), and sales/stock
data syncs to the SaaS cloud when a connection is available. The local
outbox half is implemented; the cloud endpoint and sync worker are the
next phase. Nothing in the core POS depends on sync being available.

## Implemented now

- Migration `025_SyncOutboxEvents.sql`: append-only `SyncOutboxEvents`
  table. `(TenantId, EventId)` unique for idempotent enqueue; index on
  `(TenantId, Status, NextAttemptAt)` for the worker's due query.
- `SyncOutboxService` (`ISyncOutboxService`):
  - `EnqueueSaleAsync` / `EnqueueSaleReturnAsync` /
    `EnqueueStockMovementAsync` write a JSON snapshot event
    (`SaleCompleted`, `SaleReturned`, `StockMovementRecorded`) in the
    local database. Callers should enqueue in the same unit of work as
    the business write so an event can never be lost or orphaned.
  - Enqueue is idempotent per client-generated `EventId` (GUID).
  - `GetDueAsync` returns oldest due `Pending`/`Failed` events.
  - `MarkSentAsync` / `MarkFailedAsync` track sync state with
    exponential backoff (1m → 5m → 15m → 1h → 6h cap); after 8 attempts
    the event becomes `Dead` for manual review instead of retrying
    forever.
- Tenant provisioning (migration `024_TenantActivationCodes.sql`,
  `TenantProvisioningService`): creates the tenant, seeds default master
  data + admin user, and issues a one-time activation code (SHA-256 hash
  stored only, 30-day expiry). Activation binds a POS install to the
  tenant before first sync.

## Sync model (next phase)

- **POS → cloud (append-only facts):** sales, returns, stock movements.
  These are immutable events, so there is no last-write-wins conflict:
  server stock is the sum of movements; server sales are the union of
  sale events keyed by `(TenantId, EventId)`. Re-pushing the same batch
  is safe (server dedupes on EventId).
- **Cloud → POS (master data):** products, prices, categories. Server is
  authoritative; POS pulls changes since a per-tenant watermark
  (`updated_at` + id cursor) and applies them locally. Local edits to
  master data while offline are queued as proposals or overwritten on
  next pull — decide per entity before enabling multi-device editing.
- **Worker:** background loop in the POS (or a small Windows service):
  drain due outbox events in batches of 100, POST to the cloud sync
  endpoint with tenant activation credentials, mark sent/failed per
  event from the response. Pull master data on the same cycle.
- **Ordering:** events push in local `Id` order per tenant; the server
  must not assume wall-clock order across devices.
- **Payload versioning:** add a `schemaVersion` field to payloads before
  the first cloud release so old POS versions can keep syncing.

## Open decisions before cloud endpoint

1. Cloud host for sync API (Cloudflare Workers + D1 was the earlier
   recommendation; auth service design is still pending).
2. Device identity: activation code binds tenant; per-device token
   issued at activation for revocation.
3. Master-data conflict policy (above) and who may edit products
   offline.
4. Retention: purge `Sent` events after N days locally; keep `Dead`
   events until manually resolved.
