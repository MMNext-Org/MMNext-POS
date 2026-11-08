# MMNext POS — Audit & Review Objectives

**Purpose:** Define exactly how the completion program is audited, what evidence is required, how
samples are selected, and what must be true before a release gate can be signed.

**Companion documents:**
- [`FULL-POS-AUDIT-2026-11-08.md`](FULL-POS-AUDIT-2026-11-08.md) — current findings
- [`FULL-POS-COMPLETION-PLAN.md`](FULL-POS-COMPLETION-PLAN.md) — work packages and estimates
- [`REPORT-VOUCHER-CATALOG.md`](REPORT-VOUCHER-CATALOG.md) — report/voucher scope

**Rule:** An audit objective is passed only with reproducible evidence. A verbal confirmation, a
code review comment, or “it worked on my machine” is not evidence.

---

## 1. Audit principles

1. **Evidence over opinion.** Every pass claim cites a file, command, test, SQL result, or sample
   output.
2. **Adversarial sampling.** The auditor chooses the sample; the implementer does not.
3. **Financial and stock paths are audited 100%.** There is no statistical shortcut for money.
4. **Reproduce before accepting.** If the auditor cannot reproduce a result from the recorded
   command and dataset, the objective fails.
5. **Placeholders are defects.** A method that returns fake data, throws, or silently succeeds is
   treated as missing, regardless of its file name.
6. **No self-approval.** The person who implemented a work package cannot sign its gate alone.

---

## 2. Evidence levels

| Level | Meaning | Examples | Acceptable for |
|---|---|---|---|
| **E0** | No evidence | “Done”, chat message, verbal demo | Nothing |
| **E1** | Code reference | File/line, commit hash | Design review only |
| **E2** | Automated test | Unit/integration test with assertion and output | Code-level objectives |
| **E3** | Reproducible runtime artifact | Command log + `.trx`, SQL reconciliation CSV, generated PDF, screenshot with data | Gate pass |
| **E4** | Independent reproduction | A second person re-ran E3 from the manifest and got the same result | Release certification |

Gate G1 and above require **E3** for every acceptance criterion. Release G4 requires **E4** for
financial, stock, backup/restore, and migration objectives.

---

## 3. Gates

### G0 — Baseline gate

**Question:** Is the current state reproducible and honestly documented?

| Requirement | Evidence |
|---|---|
| Clean working tree at a tagged commit | `git status`, `git tag`, commit hash |
| Release build 0 warnings / 0 errors | build log |
| Unit tests pass | `.trx` or console output with counts |
| Migration chain applies to a fresh database | migration test output |
| Audit/plan/catalog links resolve | document check |
| Stale parity documents marked superseded | file diff |

**Exit:** G0 signed by Lead Engineer + QA Lead.

### G1 — Data-safety gate

**Question:** Can any current path corrupt money, stock, or backups?

| Objective | Requirement |
|---|---|
| AO-01 | Baseline integrity maintained |
| AO-02 | Financial posting reconciles for sale, return, purchase, purchase return, payment |
| AO-03 | Stock reconciles for every movement type |
| AO-04 | Transactions roll back completely on failure |
| AO-05 | Master data CRUD validates and audits |
| AO-06 | Backup either works or fails loudly (no false success) |

**Exit:** 100% of P0 findings closed; zero S1 defects; reconciliation queries return zero rows.

### G2 — Cashier and operations gate

**Question:** Can a store run a normal day without leaving the application?

| Objective | Requirement |
|---|---|
| AO-07 | Cashier sale, payment, receipt, invoice, return |
| AO-08 | Purchasing receive/return/pay |
| AO-09 | Stock entry/issue/adjust/transfer/assembly |
| AO-10 | Tier 1 reports |
| AO-11 | Tier 1 vouchers |
| AO-12 | Permission enforcement |

**Exit:** end-to-end UAT scripts pass for cashier, storekeeper, purchaser, manager; all Tier 1
reports/vouchers have data-bearing samples.

### G3 — Parity gate

**Question:** Does the delivered surface match the agreed legacy scope?

| Objective | Requirement |
|---|---|
| AO-10 | Tier 2 reports delivered |
| AO-11 | Tier 2 vouchers delivered |
| AO-13 | Administration/SuperAdmin screens |
| AO-14 | Starman multi-site (if in release) |
| AO-15 | Localization and UX consistency |

**Exit:** catalog status has no unexplained `Missing` in the release tier; every deferral is
recorded and approved.

### G4 — Release gate

**Question:** Can this be installed, migrated, backed up, and supported?

| Objective | Requirement |
|---|---|
| AO-16 | Backup/restore and migration rehearsal |
| AO-17 | Performance and long-session stability |
| AO-18 | Security and licensing |
| AO-19 | Documentation, installer, rollback, support runbook |

**Exit:** migration control totals reconcile; restore rehearsal succeeds; no open S1/S2; sign-off
matrix complete.

### G5 — Post-release gate (first 7 days)

**Question:** Does production reconcile?

| Check | Frequency |
|---|---|
| Daily sales total vs payment total vs cash drawer | Daily |
| Stock ledger vs physical sample (20 SKUs) | Day 1 and Day 7 |
| Open AR/AP vs ledger | Daily |
| Error/crash log review | Daily |
| Backup completion and restore spot-check | Day 1 and Day 7 |

**Exit:** seven consecutive days with zero unexplained variance; otherwise roll back or hotfix.

---

## 4. Audit objectives

Each objective has an ID, question, method, sample, pass criteria, severity on failure, owner, and
gate.

### AO-01 — Baseline and traceability integrity

**Question:** Is the audited artifact the same artifact that is built and released?
**Method:** verify commit hash, tag, build output hash, migration count, test count; compare with the
baseline document.
**Sample:** 100%.
**Pass:** clean tree, tag matches, build reproducible, all documents link to the current audit.
**Failure severity:** S1 (audit invalid).
**Owner:** Lead Engineer. **Gate:** G0 and every subsequent gate.

---

### AO-02 — Financial posting correctness

**Question:** Do sales, returns, purchases, purchase returns, and payments produce internally
consistent money records?
**Method:** deterministic integration tests + SQL reconciliation on a seeded dataset.

Required scenarios:

| ID | Scenario | Expected |
|---|---|---|
| TS-FIN-01 | Cash sale, net 100, paid 100 | payment 100, open AR 0, invoice due 0, change 0 |
| TS-FIN-02 | Cash sale, net 100, paid 120 | payment 100 applied, change 20, no phantom AR |
| TS-FIN-03 | Credit sale, net 100, paid 30 | open AR 70, invoice due 70 |
| TS-FIN-04 | Return 40 against TS-FIN-01 | AR/credit 40, sale status partial/returned, stock restored |
| TS-FIN-05 | Cash purchase, net 100, paid 100 | open AP 0 |
| TS-FIN-06 | Credit purchase, net 100, paid 40 | open AP 60 |
| TS-FIN-07 | Purchase return 25 | AP reduced by 25, stock reduced by returned qty |
| TS-FIN-08 | Customer payment 70 against TS-FIN-03 | AR 0, status cleared |
| TS-FIN-09 | Supplier payment 60 against TS-FIN-06 | AP 0, status cleared |
| TS-FIN-10 | Overpayment/credit | credit record only if configured; no negative open balance |

**Reconciliation query (must return 0 rows):**

```sql
-- Sales: net = paid + open AR + credited/returned
SELECT s.Id
FROM Sales s
LEFT JOIN (SELECT SaleId, SUM(Amount) AS Paid FROM Payments WHERE PaymentType='Customer' GROUP BY SaleId) p ON p.SaleId=s.Id
LEFT JOIN (SELECT SaleId, SUM(Balance) AS OpenAR FROM CustomerOutstandings WHERE Status='Open' GROUP BY SaleId) o ON o.SaleId=s.Id
WHERE s.IsDeleted=0
  AND ABS(s.NetAmount - COALESCE(p.Paid,0) - COALESCE(o.OpenAR,0)) > 0.01;
```

The exact query must be adapted to the final schema, committed as a test asset, and stored with the
gate evidence.

**Sample:** 100% of financial mutation methods; 20 randomized transactions per scenario.
**Pass:** all scenarios pass; reconciliation returns zero rows; every money field round-trips.
**Failure severity:** S1. **Owner:** Application Lead + Finance Reviewer. **Gate:** G1.

---

### AO-03 — Stock integrity

**Question:** Does every stock mutation reconcile to the movement ledger?

**Method:**
1. Seed 50 products with opening quantities.
2. Execute: sale, return, purchase receipt, purchase return, entry, issue, adjustment, transfer,
   assembly, deassembly, stocktake.
3. Recompute each product balance from signed movement details.
4. Compare with `Products.StockQuantity`.

**Pass criteria**
- [ ] 0 mismatches across 100 random operations.
- [ ] Transfer conserves total stock: source decrease = destination increase + in-transit.
- [ ] Insufficient stock blocks sale/issue/transfer with a clear error.
- [ ] Replaying an identical request does not double-post (idempotency).
- [ ] Every movement has a type, reference, user, and timestamp.

**Sample:** 100% of movement types; 100 operations.
**Failure severity:** S1. **Owner:** Inventory Lead. **Gate:** G1/G2.

---

### AO-04 — Transaction atomicity and rollback

**Question:** If any step fails, is the whole transaction rolled back?

**Method:** fault injection at each step of sale, purchase, return, transfer:
- detail insert failure;
- stock decrement failure;
- payment insert failure;
- outstanding insert failure;
- audit insert failure;
- commit failure.

**Pass:** no partial header, no orphan details, no stock change, no payment/outstanding row; the
error is surfaced to the caller; a retry succeeds once the fault is removed.
**Sample:** 100% of transactional services.
**Failure severity:** S1. **Owner:** Application Lead. **Gate:** G1.

---

### AO-05 — Master data CRUD and validation

**Question:** Can an administrator create, edit, deactivate, and search core master data with valid
data only?

Entities in scope: Product, Customer, Supplier, Category, Unit, Currency, Tax, Discount, Location,
Company, User, Role, Group, Expense Type.

**Method:** UI/API-level CRUD for each entity; duplicate and boundary tests.

**Pass criteria**
- [ ] Create/edit/deactivate works for every entity.
- [ ] Required fields, max lengths, numeric ranges, and uniqueness are enforced.
- [ ] Soft delete preserves history and hides the record from active lists.
- [ ] Every mutation writes an audit row with before/after values.
- [ ] Search/filter returns correct results for SKU, name, barcode, phone, email.

**Sample:** 100% of P0 entities (Product, Customer, Supplier, Company, User, Tax); 30% random for
P1/P2 entities.
**Failure severity:** S1 for Product/Customer/Supplier/User; S2 for others.
**Owner:** WinForms Lead. **Gate:** G1.

---

### AO-06 — Backup and restore truthfulness

**Question:** Does the system tell the truth about backups?

**Method:**
1. Create a backup with files and database.
2. Inspect the zip: non-empty `database.sql`, `CREATE TABLE`, `INSERT` statements.
3. Restore into a scratch database.
4. Compare table counts and control totals.
5. Trigger a dump failure (bad credentials/path) and observe the UI.

**Pass criteria**
- [ ] Backup contains a real dump and the configured files.
- [ ] Restore reproduces table counts and control totals.
- [ ] Failure returns failure to the UI; no success message on failure.
- [ ] Backup retention deletes only expired files, never the newest good backup.

**Sample:** 100%.
**Failure severity:** S1. **Owner:** Infrastructure Lead. **Gate:** G1.

---

### AO-07 — Cashier sale and payment

**Question:** Can a cashier complete every supported sale type correctly?

**Scenarios:** cash, card, bank transfer, QR, credit, walk-in, discounted, taxed, multi-line,
barcode-scanned, held/resumed, voided, reprinted.

**Pass criteria**
- [ ] Payment panel validates tender and computes change.
- [ ] Walk-in sale completes without a named customer.
- [ ] Discount/tax appear in DB, receipt, and invoice.
- [ ] Barcode scan adds the exact product or shows “not found”.
- [ ] Hold/resume restores all lines.
- [ ] Void is blocked for returned sales and restores stock where designed.
- [ ] Receipt/invoice preview and print contain real data; reprint is marked.

**Sample:** 100% of sale types; 3 edge cases per type.
**Failure severity:** S1. **Owner:** WinForms Lead. **Gate:** G2.

---

### AO-08 — Returns and refunds

**Question:** Does a return restore stock and money exactly once?

**Pass criteria**
- [ ] Return is initiated from an invoice and cannot exceed returnable quantity.
- [ ] Stock is restored by the returned quantity only.
- [ ] Customer credit/refund equals the returned value including tax/discount allocation.
- [ ] Sale status becomes `PartiallyReturned` or `Returned`.
- [ ] Duplicate submission is blocked (idempotency).
- [ ] Return voucher prints.

**Sample:** 100% of return paths; 10 randomized quantities.
**Failure severity:** S1. **Owner:** Application Lead. **Gate:** G2.

---

### AO-09 — Purchasing, receiving, and payables

**Question:** Does purchasing update stock and AP exactly once?

**Pass criteria**
- [ ] Purchase order does not increase stock until receipt.
- [ ] Partial receipt increases stock by received quantity only.
- [ ] Purchase return decreases stock and AP.
- [ ] Payment allocation clears the selected payable.
- [ ] Purchase invoice/voucher prints.
- [ ] No header-only path remains in the UI.

**Sample:** 100% of purchase paths.
**Failure severity:** S1. **Owner:** Purchasing Lead. **Gate:** G2.

---

### AO-10 — Inventory and warehouse operations

**Question:** Do transfer, assembly, expiry, barcode, and stocktake behave correctly?

**Pass criteria**
- [ ] Transfer requires detail lines and sufficient source stock.
- [ ] Transfer receive updates destination and clears in-transit.
- [ ] Assembly checks components and rolls up cost.
- [ ] Expired stock is blocked/warned.
- [ ] Barcode PNG decodes to the input value.
- [ ] Stocktake variance posts an adjustment with reason.
- [ ] Stock valuation equals quantity × cost.

**Sample:** 100% of operations; 20 random SKUs.
**Failure severity:** S1 for stock, S2 for barcode/valuation.
**Owner:** Inventory Lead. **Gate:** G2.

---

### AO-11 — Reporting correctness

**Question:** Do reports contain real, reconcilable data?

**Method:** For each delivered report:
1. Run against a seeded dataset.
2. Compare row count and key totals to an independent SQL query.
3. Change parameters and confirm the result changes correctly.
4. Export PDF/Excel and inspect.

**Pass criteria**
- [ ] No placeholder/dynamic fallback for a delivered report code.
- [ ] Row count and totals reconcile to SQL (0 variance).
- [ ] Date/location/customer/product filters work.
- [ ] Export opens and contains the expected pages/rows.
- [ ] Report menu code resolves to the report.
- [ ] Tier 1: 100% pass. Tier 2: 100% smoke, 20% deep reconciliation.

**Sample:** Tier 1 100%; Tier 2 20% random; Tier 3 10% random.
**Failure severity:** S1 for financial reports, S2 for operational.
**Owner:** Reporting Lead + Finance Reviewer. **Gate:** G2/G3.

---

### AO-12 — Voucher and print fidelity

**Question:** Does the printed document match the transaction and the configured layout?

**Checklist per voucher:** company header/logo, document number, date, customer/supplier, lines,
quantity/price/discount/tax, totals, paid/change, footer, page numbers, reprint mark.

**Pass criteria**
- [ ] 100% of Tier 1 vouchers produce a data-bearing preview/PDF.
- [ ] Thermal width and A4/A5 settings are honored.
- [ ] Totals match the transaction record exactly.
- [ ] Reprint increments the counter and is marked.
- [ ] Barcode label variants print at the correct size.

**Sample:** 100% Tier 1; 30% Tier 2.
**Failure severity:** S1 for sale/purchase/payment vouchers; S2 for internal vouchers.
**Owner:** Reporting Lead. **Gate:** G2/G3.

---

### AO-13 — Permissions, security, licensing

**Question:** Can a user do only what their role permits, and is the app licensed correctly?

**Method:** role matrix (Admin, Manager, Cashier, Warehouse) × actions (view, create, edit, delete,
export, approve, administer) × screens.

**Pass criteria**
- [ ] Direct navigation cannot bypass permissions.
- [ ] Menu codes are enforced server-side (service or repository), not only hidden in the UI.
- [ ] Passwords are hashed; no plaintext credentials in logs.
- [ ] License expiry/activation/device binding behaves as specified.
- [ ] Failed login and lockout behavior is correct.
- [ ] No secrets in source or logs.

**Sample:** 100% of roles × P0 actions; 20% random for P1.
**Failure severity:** S1 for privilege escalation; S2 for UX.
**Owner:** Security Reviewer + Lead Engineer. **Gate:** G2/G4.

---

### AO-14 — Administration and audit screens

**Question:** Can an administrator investigate and repair data safely?

**Pass criteria**
- [ ] Invoice/deleted/edited/stock/customer/supplier/user/warehouse/transaction logs are readable
      and filterable.
- [ ] Every repair action requires confirmation and writes an audit row.
- [ ] Script execution is allow-listed, dry-runnable, and audited.
- [ ] No screen exposes another company's data.

**Sample:** 100% of released screens.
**Failure severity:** S1 for destructive tools; S2 for read-only gaps.
**Owner:** Admin Lead. **Gate:** G3.

---

### AO-15 — Starman multi-site

**Question:** Do cross-site operations conserve stock and money?

**Pass criteria**
- [ ] Send/receive transfer reconciles source, in-transit, destination.
- [ ] Duplicate sync messages do not double-post.
- [ ] Sale-price transfer is approved and auditable.
- [ ] Consolidated and per-site reports reconcile.

**Sample:** 100% of sync operations; 2-site and 3-site topologies.
**Failure severity:** S1. **Owner:** Starman Lead. **Gate:** G3 (if in release).

---

### AO-16 — Localization and UX consistency

**Question:** Is the application usable in Burmese and English without layout breakage?

**Pass criteria**
- [ ] All visible strings come from the language resource; no hard-coded English in new screens.
- [ ] Zawgyi input works in search and text fields.
- [ ] Fonts render without clipping at 100%/125%/150% DPI.
- [ ] Keyboard flow: Enter adds line, F3 search, Esc cancels, barcode scanner works.
- [ ] Error messages are actionable and localized.

**Sample:** 100% of P0 screens; 20% random P1.
**Failure severity:** S2. **Owner:** QA Lead. **Gate:** G3.

---

### AO-17 — Performance and long-session stability

**Question:** Does the app stay responsive with realistic data and a full-day session?

**Dataset:** 10,000 products, 100,000 sale details, 20,000 sales, 5,000 customers.

**Pass criteria (targets to be confirmed with the product owner)**
- [ ] Product search p95 < 500 ms.
- [ ] Sales list first page p95 < 2 s.
- [ ] Sale save p95 < 1 s for 20 lines.
- [ ] Report Tier 1 generation p95 < 10 s.
- [ ] 8-hour session / 500 transactions: memory growth < 20%, no crash, no handle leak.
- [ ] No unbounded `GetAllAsync` on high-volume list pages without a documented limit.

**Sample:** 3 runs; median reported.
**Failure severity:** S2. **Owner:** Lead Engineer. **Gate:** G4.

---

### AO-18 — Backup, restore, and migration rehearsal

**Question:** Can the business cut over from FusionPOS and recover from failure?

**Pass criteria**
- [ ] Legacy extract loads into the new schema with a documented mapping.
- [ ] Control totals reconcile: sales count/value, purchase count/value, stock quantity/value,
      customer/supplier balances, payments, expenses.
- [ ] Every rejected row is logged with a reason; no silent drops.
- [ ] Backup/restore rehearsal succeeds on a scratch environment.
- [ ] Rollback to the legacy system is documented and tested.

**Sample:** 100% of control totals; 100% of rejected-row categories.
**Failure severity:** S1. **Owner:** Migration Lead + Finance Reviewer. **Gate:** G4.

---

### AO-19 — Documentation, installer, and support readiness

**Question:** Can a new operator install, configure, and support the release?

**Pass criteria**
- [ ] Installer runs on a clean Windows machine with the supported MySQL version.
- [ ] First-run setup, license activation, and company configuration work.
- [ ] Release notes list changes, known issues, and migration steps.
- [ ] Support runbook covers backup/restore, logs, common failures, and rollback.
- [ ] All parity documents are current and linked.

**Sample:** 100%.
**Failure severity:** S2. **Owner:** Release Manager. **Gate:** G4.

---

## 5. Sampling rules

| Area | Sample |
|---|---|
| Financial mutation paths | 100% of methods + 20 randomized transactions per scenario |
| Stock mutation paths | 100% of types + 100 randomized operations |
| P0 screens (Product, Sale, Payment, Purchase, Stock, Reports, Backup) | 100% |
| P1 screens | 100% smoke + 30% deep |
| P2/P3 screens | 20% random per gate, different sample each gate |
| Reports | Tier 1 100%; Tier 2 20%; Tier 3 10% |
| Vouchers | Tier 1 100%; Tier 2 30% |
| Permissions | 100% role × P0 action matrix |
| Random audit sample | 10% of all P1 items, chosen by the auditor |

The sample list is recorded before execution and attached to the evidence bundle. Replacing a
sampled item requires a written reason.

---

## 6. Defect severity and exit criteria

| Severity | Definition | Examples | Exit rule |
|---|---|---|---|
| **S1 — Critical** | Money/stock corruption, data loss, false backup success, privilege escalation, release blocker | Phantom AR, double stock, restore lie, cashier can administer | Zero open before any gate; fix + regression test |
| **S2 — High** | Major workflow missing or wrong output | No receipt print, header-only purchase, report placeholder | Zero open for the target tier |
| **S3 — Medium** | Usability/parity gap with a workaround | Missing filter, layout issue, missing niche report | May ship with approved deferral |
| **S4 — Low** | Cosmetic or documentation | Label typo, spacing | Backlog |

A gate cannot be signed with an open S1. An S2 can be deferred only with a written product-owner
acceptance and a target work package.

---

## 7. Sign-off matrix

| Gate | Lead Engineer | QA Lead | Product Owner | Finance Reviewer | Operations Reviewer | Security Reviewer |
|---|---|---|---|---|---|---|
| G0 Baseline | ✓ | ✓ | — | — | — | — |
| G1 Data safety | ✓ | ✓ | ✓ | ✓ | — | — |
| G2 Cashier/ops | ✓ | ✓ | ✓ | ✓ | ✓ | — |
| G3 Parity | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| G4 Release | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| G5 Post-release | ✓ | — | ✓ | ✓ | ✓ | — |

No individual may sign the same gate as both implementer and sole reviewer.

---

## 8. Evidence bundle format

Create one folder per gate:

```text
docs/parity/evidence/YYYY-MM-DD-GX-WPnn/
  manifest.md          # objective IDs, commit, environment, dataset, sample list
  commands.log         # exact commands and timestamps
  test-results.trx     # unit/integration results
  reconciliation/      # SQL queries + CSV outputs
  samples/             # PDFs, receipts, invoices, vouchers, screenshots
  defects.md           # open/closed findings with severity
  sign-off.md          # names, roles, decision, date
```

`manifest.md` must answer: what was tested, on which commit, with which dataset, by whom, and how
to reproduce it.

### Audit finding record template

```markdown
### FIND-YYYY-NNN — <title>

- **Severity:** S1/S2/S3/S4
- **Objective:** AO-xx
- **Work package:** WPxx
- **Status:** Open / Fixed / Verified / Deferred
- **Evidence:** file:line, command, test name, or sample path
- **Expected:** …
- **Actual:** …
- **Impact:** …
- **Fix:** …
- **Regression test:** …
- **Verified by / date:** …
```

---

## 9. Objective-to-gate matrix

| Objective | G0 | G1 | G2 | G3 | G4 | G5 |
|---|---|---|---|---|---|---|
| AO-01 Baseline | ✓ | ✓ | ✓ | ✓ | ✓ | — |
| AO-02 Financial posting | — | ✓ | ✓ | ✓ | ✓ | ✓ |
| AO-03 Stock integrity | — | ✓ | ✓ | ✓ | ✓ | ✓ |
| AO-04 Atomicity | — | ✓ | ✓ | ✓ | ✓ | — |
| AO-05 Master data CRUD | — | ✓ | ✓ | ✓ | — | — |
| AO-06 Backup truthfulness | — | ✓ | ✓ | ✓ | ✓ | ✓ |
| AO-07 Cashier sale | — | — | ✓ | ✓ | ✓ | ✓ |
| AO-08 Returns | — | — | ✓ | ✓ | ✓ | ✓ |
| AO-09 Purchasing | — | — | ✓ | ✓ | ✓ | ✓ |
| AO-10 Inventory | — | — | ✓ | ✓ | ✓ | ✓ |
| AO-11 Reports | — | — | ✓ | ✓ | ✓ | ✓ |
| AO-12 Vouchers | — | — | ✓ | ✓ | ✓ | ✓ |
| AO-13 Permissions/security | — | — | ✓ | ✓ | ✓ | ✓ |
| AO-14 Administration | — | — | — | ✓ | ✓ | — |
| AO-15 Starman | — | — | — | ✓ | ✓ | — |
| AO-16 Localization/UX | — | — | — | ✓ | ✓ | ✓ |
| AO-17 Performance | — | — | — | — | ✓ | ✓ |
| AO-18 Migration/restore | — | — | — | — | ✓ | ✓ |
| AO-19 Documentation/release | — | — | — | — | ✓ | ✓ |

---

## 10. Cadence and non-compliance

- **Per work package:** self-check against the objective; attach E2 evidence.
- **Per gate:** independent audit with E3 evidence; E4 for G4 financial/stock/migration items.
- **Weekly:** defect triage; sample list for the next gate recorded.
- **Monthly:** re-read this document and the audit; retire objectives that no longer apply only with
  a written reason.

If an auditor cannot reproduce a result:

1. Mark the objective **Failed (unreproducible)**.
2. Open an S2 finding against the work package.
3. Do not accept a replacement verbal explanation.
4. Re-audit only after the evidence is corrected and re-run from a clean environment.

If a placeholder is found in a path claimed complete:

1. Reclassify the item to `Placeholder`.
2. Reopen the work package.
3. Add a regression test that fails on the placeholder behavior.

---

## 11. Audit quick-reference checklist (per gate)

- [ ] Commit/tag matches the manifest.
- [ ] Clean build, 0 warnings.
- [ ] Unit tests pass; integration tests pass or the limitation is recorded.
- [ ] Sample list recorded before execution.
- [ ] 100% of financial and stock paths exercised.
- [ ] Reconciliation queries return zero unexplained rows.
- [ ] No placeholder/empty handler in the audited path.
- [ ] Evidence paths exist and open.
- [ ] Defects triaged; no open S1.
- [ ] Sign-off matrix completed by independent reviewers.

---

*Provenance: written 2026-11-08 to govern the completion program described in
`FULL-POS-COMPLETION-PLAN.md`. Thresholds marked “target” must be confirmed with the product owner
at G0; all other pass criteria are mandatory.*
