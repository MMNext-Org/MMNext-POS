# Tenant Isolation — Phase 1 (SaaS foundation)

Tenant = Company. `TenantId` equals `Company.Id` on every business row.

## What Phase 1 does
- `EntityBase` (and `SaleDetail`, which does not inherit it) carries
  `TenantId`, defaulting to `TenantConstants.DefaultTenantId = 1`.
- Migration `022_AddTenantId.sql` adds `TenantId INT NOT NULL DEFAULT 1`
  plus an index to all 82 business tables. Existing rows backfill to
  tenant 1, so single-company installs behave exactly as before.
- `TenantContext` (AsyncLocal) holds the current tenant. It is set at
  login from `User.CompanyId` via `UserSession`, reset on logout, and
  defaults to tenant 1 when unset (tests, background jobs, pre-login).
- `GenericRepository<T>` enforces isolation for all CRUD it serves:
  inserts stamp the current tenant (callers cannot insert cross-tenant),
  and GetById/GetAll/GetPage/Update/Delete filter by `TenantId`.
  `TenantId` is never overwritten on update.

## Known Phase 1 limits (Phase 2 work)
- Repositories/services with hand-written SQL (reports, dashboard,
  sales/stock flows) do not yet filter by TenantId. They must be audited
  and given the same filter before multi-tenant hosting. Until then the
  product remains single-tenant per database; Phase 1 is the data-model
  and generic-CRUD foundation, not a hosting-ready isolation boundary.
- Unique constraints (SKU, invoice numbers, usernames) are still global;
  they need composite `(TenantId, ...)` uniqueness in Phase 2.
- Tenant provisioning, billing, and offline sync are later SaaS phases.
