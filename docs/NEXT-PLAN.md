# MMNext POS — Next Plan (2026-12-22)

Status snapshot: DevExpress migration complete (PR #15), tenant isolation +
provisioning + offline-sync outbox/worker + AI services (forecast, sale plan,
segmentation, anomaly, Burmese assistant) + 5 themes (PR #16, stacked on
PR #15). Full QA pass 2026-12-22: solution builds 0 errors; Application tests
493/493 pass (reflection harness; sandbox blocks testhost loopback);
real-data scenario tests added with hand-verified numbers.

Known design gaps carried into this plan (not hidden):
- Stock is global (`Products.StockQuantity`); there is no per-location stock
  table yet, so multi-branch stock separation is not real yet (QA C2).
- Migrations 022–026 have not run against a real MySQL yet.
- WinForms UI has not been visually tested on Windows yet.
- The NVIDIA API key that was once tracked is still in git history and must
  be rotated by Leo.
- `docs/archive/*` deletions and the CI DevExpress license steps still need
  a manual GitHub-side cleanup before merge (batch push cannot delete).

---

## Phase A — Merge & test (first, blocks everything else)

Scope: land PR #15 then PR #16 safely.

1. Leo: Windows manual test of PR #15 branch (checklist in PR body):
   login/sidebar by role, NewSale barcode/qty clamp/change/Ctrl+S/receipt,
   LiveSale, ReportsViewer preview + barcode labels, Myanmar toggle/font,
   Appearance page theme switching + persistence across restart.
2. Leo: delete `docs/archive/*` on GitHub, remove the two DevExpress license
   steps from `.github/workflows/ci.yml` (GitHub App lacks workflows
   permission), rotate the NVIDIA key.
3. Merge PR #15 → retarget PR #16 to `main` → CI green (Windows unit tests
   + Ubuntu Testcontainers MySQL integration tests, which finally exercise
   migrations 022–026 on real MySQL) → merge PR #16.
4. Tag a release (`v*.*.*`) so release.yml publishes the self-contained
   win-x64 ZIP; smoke-test the ZIP on a clean Windows machine/VM.

Risks: visual regressions only visible on Windows; migration SQL dialect
issues only visible on MySQL; format gate (CRLF) failures in CI.
Verify: CI all jobs green; manual checklist signed off; release ZIP runs
and completes a sale + receipt print.

## Phase B — MMNext-SaaS cloud (repo: thihakyaw-leo/MMNext-SaaS)

Existing state (checked 2026-12-22): Cloudflare "saas-admin-template" —
Astro + shadcn/ui + Workers + D1, customers/subscriptions admin, API-token
auth, migrations 0001–0003. This is the right free-tier home for the cloud
side; do not start a second stack.

Scope: sync endpoint + tenant/billing/auth for POS devices.

1. Design doc in MMNext-SaaS (`docs/SYNC-DESIGN.md`): event envelope
   (tenantId, eventId, type, occurredAt, payload), idempotent ingest
   (`UNIQUE(tenant_id, event_id)`), device token auth (per-device, hashed
   at rest, revocable), master-data pull (products/prices with version
   cursor), conflict policy (append-only facts; master data server-wins).
2. D1 migration 0004: `tenants`, `devices`, `sync_events`,
   `master_data_versions` (+ indexes). No secrets in repo; tokens only via
   `wrangler secret` / `.dev.vars` (gitignored).
3. API routes: `POST /api/sync/events` (batch ingest, dedupe, per-event
   ack), `GET /api/sync/master-data?since=` (cursor pull),
   `POST /api/devices/activate` (activation code → device token),
   admin routes stay behind the existing API token.
4. POS side: fill `Sync:Endpoint` config, store device token in Windows
   credential storage (not appsettings), activation flow in License page.
5. Billing: plans in existing `subscriptions` tables; tenant ↔ customer
   mapping; manual payment confirmation first (Phase C adds QR).
6. Auth hardening: rate limit on activate/ingest, payload size cap,
   tenant isolation tests (device of tenant A cannot read/write tenant B).

Risks: D1 free-tier limits (rows read/written per day) — batch events and
store compact payloads; clock skew on devices (server receive-time is
authoritative for ordering, eventId for dedupe).
Verify: local `wrangler dev` + D1 local migrations; ingest same batch twice
→ second is all duplicates, zero double-count; cross-tenant token rejected;
POS offline → online drains outbox to zero. **No deploy without Leo's
explicit approval.**

## Phase C — POS features

1. **KBZPay / WavePay QR**: generate payment QR per sale (amount + invoice
   ref), manual confirm first; merchant API integration only if Leo has
   merchant accounts. Verify: QR scans in both apps with correct amount.
2. **E-receipt (Viber/Telegram)**: share receipt PDF/image via deep link;
   no customer data leaves the device except what the cashier sends.
   Verify: receipt opens correctly in both apps, Myanmar text intact.
3. **Auto-update**: check GitHub Releases on startup, download ZIP/MSI,
   verify checksum, prompt to install; never auto-install silently.
   Verify: old build detects new tag, updates, data intact.
4. **Backup/restore hardening**: scheduled backup status surfacing,
   restore drill into scratch DB (already partly built), off-device copy
   reminder. Verify: restore drill passes on a copy of real data.
5. **Per-location stock** (closes QA C2): `ProductStock(ProductId,
   LocationId, Quantity)` + migration backfilling current global stock to
   the default location; decrement/increment become location-scoped;
   transfer moves between locations. Verify: branch A sale cannot consume
   branch B stock; totals reconcile with movements.

Risks: payment QR specs change; update mechanism must never brick a shop's
POS (keep previous version runnable).
Verify per feature as above + unit tests for money paths.

## Phase D — AI product plan (Leo, 2026-12-22)

### D1. Built-in AI in the POS (BYOK: Gemini + ChatGPT)

The shop owner connects their own Gemini or OpenAI (ChatGPT) account.
Neither provider offers consumer OAuth for third-party desktop apps, so
"login" = the owner pastes their own API key in Settings (BYOK), with a
"Test connection" button and a link to where to get a key.

- `IAiProvider` implementations: `GeminiAiProvider` +
  `OpenAiProvider` (scaffolded 2026-12-22 in
  `Application/Services/AiProviders.cs`, fake-handler tests, no real key).
  NVIDIA free endpoint stays prototyping-only, never a product dependency.
- Key storage: `ISecretStore` seam; WinForms host implements it with
  Windows DPAPI (CurrentUser). Keys are never written to appsettings, the
  POS database in plain text, logs, or MMNext cloud — they go only to the
  chosen provider's API over HTTPS.
- Settings UI design: AI section in Settings — provider picker
  (None/Gemini/ChatGPT), masked key field, Test button, model name field
  (sensible default), consent toggle ("send anonymized aggregates to my
  AI provider"), Remove key button. Assistant page shows which provider
  is active, or "template mode" when none.
- Grounding rule unchanged: figures always come from report tools; the
  LLM only phrases Burmese explanations. Provider failure/offline falls
  back to template answers; POS never blocks on AI.
- Sale-plan/forecast explanations in chat; anomaly digest summary.
- Voice input: Burmese speech-to-text into the assistant box
  (Edge/Whisper class service; offline fallback = typing).

Verify: fake-handler provider tests (done); on Windows, owner key →
Test succeeds → assistant answer numbers match report exactly; remove
key → template mode; DPAPI blob unreadable by another Windows user.

### D2. Pro version: Muse-connected tier

Pro users connect their Muse to their POS through MMNext-SaaS: Leo (or a
Pro shop owner) asks their own Muse about sales/stock/anomalies and can
drive approved actions, without opening the POS.

- MMNext-SaaS exposes a tenant-scoped read API over synced events
  (`GET /api/pro/summary`, `/api/pro/top-products`, `/api/pro/low-stock`,
  `/api/pro/anomalies`) authenticated by a per-tenant Pro token
  (hashed at rest, revocable, shown once) — same device-token machinery
  as Phase B, separate scope.
- A Muse custom connector (docs + helper in the user's workspace, like
  `custom.nvidia`) wraps that API so Muse can query it as a tool.
  Read-only first; write actions (e.g. create promo plan draft) only
  behind explicit per-action approval in chat.
- Data boundary: Muse sees only the Pro tenant's synced aggregates;
  raw customer PII excluded by default; every Pro API call audit-logged
  in D1; token revocation kills access immediately.
- Depends on Phase B sync being live for that tenant.

### Tier table (design)

| Capability | Free | Standard | Pro |
|---|---|---|---|
| Offline POS core (sale/stock/reports) | ✅ | ✅ | ✅ |
| 5 themes, Burmese UI | ✅ | ✅ | ✅ |
| Rule-based forecast/sale plan/anomaly/segmentation | ✅ | ✅ | ✅ |
| Burmese assistant (template answers) | ✅ | ✅ | ✅ |
| Built-in AI with own Gemini/ChatGPT key (BYOK) | — | ✅ | ✅ |
| Cloud sync + multi-device | — | ✅ | ✅ |
| Multi-branch dashboard (Phase E) | — | ✅ | ✅ |
| E-receipt / payment QR (Phase C) | — | ✅ | ✅ |
| Muse connector (ask/manage POS from Muse) | — | — | ✅ |
| Pro API + audit log + priority support | — | — | ✅ |

Tier enforcement: subscription status in MMNext-SaaS
(`customer_subscriptions`) → signed entitlement checked by POS on
activation/refresh; offline grace period so a shop never stops selling
because a check failed. Free tier must stay genuinely useful offline.

Risks: provider pricing/ToS changes (BYOK keeps cost on the owner);
LLM inventing figures (tool-grounding tests); Pro token leakage
(hash + revoke + audit); entitlement check must fail open for selling,
fail closed for Pro features only.
Verify: tier matrix tests; Pro token of tenant A cannot read tenant B;
revoked token rejected; assistant numbers exact with/without provider.

## Phase E — Multi-branch dashboard

1. Cloud read model from sync events (D1 aggregates per tenant/branch/day).
2. Dashboard in MMNext-SaaS admin: sales by branch, top products, low
   stock across branches, anomaly flags; Burmese/English toggle.
3. POS-side branch comparison page for owners with multiple locations
   (depends on Phase C per-location stock).

Risks: aggregate correctness vs POS reports — reconcile totals in tests
with the same fixture data on both sides.
Verify: dashboard totals equal POS report totals for a seeded dataset.

## Phase F — External device integration (Leo, 2026-12-22)

### Current state (audited 2026-12-22)

Already present:
- `PrinterSetting` model + CRUD UI (Printers page): printer name, document
  type routing (Receipt/Invoice/Voucher/Label/Report), paper size
  (80mm/58mm/A4/A5), paper width, copies, characters-per-line,
  `OpenCashDrawer`, `AutoCut`, default flag.
- Native print engine (`Reports/Engine/`): GDI+ `PrintDocument`,
  preview/print dialogs, thermal voucher/receipt templates, Code128
  barcode labels, dependency-free PDF export.
- Barcode scanner as keyboard wedge: NewSale/LiveSale search box +
  Enter → `GetByBarcodeAsync` exact match, duplicate scan increments qty.

Gaps:
- Print path does **not** consume `PrinterSetting` yet: no automatic
  routing to the configured printer, `OpenCashDrawer`/`AutoCut` flags are
  stored but never sent to hardware.
- No raw ESC/POS output (USB/LAN/Bluetooth thermal), no serial/USB-HID
  scanner mode, no QR scanner handling beyond wedge text, no cash-drawer
  kick command, no customer display, no weighing-scale serial reader.
- No device settings UI beyond printer CRUD: no test print, no device
  discovery/status, no per-device connection settings.

### Design

1. **Device abstraction** (`Application/Devices/`): `IReceiptPrinter`,
   `ILabelPrinter`, `ICashDrawer`, `IBarcodeScanner`, `ICustomerDisplay`,
   `IWeighingScale` — each with a no-op/null implementation so the POS
   runs with zero devices attached. Transport seam: Windows spooler
   (GDI+, existing), raw ESC/POS over USB (WinUSB/spooler raw), LAN
   (TCP 9100), Bluetooth SPP (virtual COM). One ESC/POS command builder
   (init, text with Myanmar raster fallback, barcode/QR, cut, drawer
   kick `ESC p`) shared by all transports; unit-test the byte stream.
2. **Printers**: thermal receipt 80mm/58mm (ESC/POS or spooler),
   A4/A5 invoice/voucher (spooler, existing engine), barcode label
   printer (label sheet + ESC/POS/TSPL later if a shop needs it).
   Receipt flow: sale saved → route by `PrinterSetting.DocumentType` →
   print copies → auto-cut → drawer kick if enabled. Print failure never
   rolls back a sale; queue + reprint button instead.
3. **Scanners**: keyboard wedge (existing, keep), serial/USB-HID mode
   with prefix/suffix config, QR scanner (same text path; QR payloads
   for payment/member codes parsed by prefix). Global scan capture on
   sale screens so focus loss does not eat scans.
4. **Cash drawer**: printer kick (RJ11 via thermal printer) first;
   direct USB/serial drawer later. Kick only on cash sale / manual
   button with permission + audit log entry.
5. **Customer display**: second-screen window (amount/change, Myanmar)
   first — free and hardware-agnostic; VFD pole display (serial ESC/POS
   display commands) as an option.
6. **Weighing scale**: serial reader (common protocols: continuous
   weight string), stable-weight detection, weight → qty for weighed
   products with price-per-kg. Manual weight entry always available.
7. **Device settings UI**: Devices page — per device type: connection
   (spooler printer picker from installed printers / LAN IP:port / COM
   port + baud / Bluetooth), paper size, characters-per-line, auto-cut
   on/off, drawer kick on/off, copies, **Test print / Test scan / Test
   drawer** buttons, status indicator. Settings stored per device
   (local, not synced — hardware differs per branch), tenant-scoped
   defaults via `PrinterSetting`.

Risks: Myanmar text on thermal printers (most ESC/POS fonts lack
Myanmar shaping → render receipt lines as raster image when Myanmar is
present, text mode otherwise); cheap LAN/Bluetooth printers dropping
connections (retry + spool queue); scale protocol variety (start with
the two most common, config-driven parser).
Verify: ESC/POS byte-stream unit tests; test print on real 80mm + 58mm
hardware with Myanmar receipt; drawer kicks only on cash; scan-to-cart
with wedge + serial scanner; scale weight lands in qty; POS fully
usable with all devices unplugged.

Order: F1 print routing consuming `PrinterSetting` + test print →
F2 ESC/POS thermal + drawer kick → F3 scanner modes → F4 customer
display window → F5 scale. Each step its own PR; hardware verification
by Leo on real devices before calling it done.

---

## Order of execution

A (merge/test) → B1–B3 scaffold (design + D1 + ingest API, local only) →
C5 per-location stock → F1–F2 devices (print routing, thermal, drawer) →
B4–B6 wiring → C1–C4 → D → E → F3–F5.
Each phase lands as its own PR with tests; nothing deploys or merges
without Leo's go-ahead where noted.
