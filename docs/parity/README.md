# MMNext POS — Parity Matrix Index

> **Status note (2026-11-08):** This index is the entry point for **two** layers of record.
> The 2026-11-08 full audit is authoritative for current status; `PARITY-MATRIX.md` and
> `Legacy-Module-Inventory.md` are retained as historical traceability and contain rows that the
> audit reclassifies as `Partial`, `Placeholder`, or `Missing`. See **Documents** below.

This directory holds the traceable parity matrix that maps every legacy FusionPOS screen, menu item, report, voucher, field, validation rule, and permission to the status of its replacement in MMNext POS.

## Legend

| Status | Meaning |
|---|---|
| `Verified` | New implementation exists and has been tested against the intended behavior. |
| `Implemented—needs QA` | Code exists but lacks documented scenario coverage or parity evidence. |
| `Partial` | Main path exists, but one or more important workflows, validations, permissions, or print/export paths are missing. |
| `Placeholder` | A control or method exists but returns fake/static data, throws, or does nothing. |
| `Missing` | No usable replacement exists. |
| `Deferred` | Postponed with an owner-approved reason and a recorded target work package. |
| `Not in scope` | Explicitly excluded and recorded with an owner-approved reason. |

## Priority

| Priority | Meaning |
|---|---|
| `P0 — Critical` | Blocks financial or stock accuracy, data safety, or release readiness. |
| `P1 — High` | Required for cashier/operations daily work. |
| `P2 — Medium` | Required for a complete workflow or administration. |
| `P3 — Low` | Nice-to-have or deferred with approved reason. |

## Documents

### Authoritative completion program (2026-11-08)

| File | Description |
|---|---|
| [FULL-POS-AUDIT-2026-11-08.md](FULL-POS-AUDIT-2026-11-08.md) | Authoritative gap audit — module status, findings F-01–F-21, scorecard, evidence index. |
| [FULL-POS-COMPLETION-PLAN.md](FULL-POS-COMPLETION-PLAN.md) | Work packages WP0–WP13, acceptance criteria, release tiers R0–R3, estimates. |
| [AUDIT-REVIEW-OBJECTIVES.md](AUDIT-REVIEW-OBJECTIVES.md) | Review gates G0–G5, objectives AO-01–AO-19, evidence levels, sampling, sign-off. |
| [REPORT-VOUCHER-CATALOG.md](REPORT-VOUCHER-CATALOG.md) | All 166 legacy report/voucher templates with T1/T2/T3 tiering. |

### Module and feature records

| File | Module | Description |
|---|---|---|
| [PARITY-MATRIX.md](PARITY-MATRIX.md) | All modules | Master traceability matrix. **Historical** — rows contradicted by the 2026-11-08 audit are treated as superseded. |
| [Search-Parity.md](Search-Parity.md) | Search | Phase 2b search parity: implementation map, settings, tests, deferred mobile API. |
| [Financial-Integrity-Parity.md](Financial-Integrity-Parity.md) | Sales / Purchasing | WP1.1–WP1.2 posting contract, money columns, receive idempotency, evidence, remaining gaps. |
| [Sales-Hardening-Parity.md](Sales-Hardening-Parity.md) | Sales | Phase 2 sales hardening records (pre-audit). |

## Owner Abbreviations

| Owner | Role |
|---|---|
| App Lead | Application Layer Lead |
| Infra Lead | Infrastructure / DB Lead |
| WinForms Lead | Presentation Layer Lead |
| Reports Lead | Reports / Vouchers Lead |
| Localization Owner | Myanmar Unicode / Fonts |
| Security Owner | Authorization / Licensing |
| Ops Owner | Backup / Restore / Migration |
| QA Lead | Testing / Verification |
| Product Owner | Scope / Acceptance |

## Rules

1. A component may never be promoted to `Verified` on the basis of file existence alone; test scenario results, parity evidence artifacts, and an accepted-difference note (where applicable) are required.
2. Every `Missing` component must have a priority and an owner.
3. Any `Not in scope` decision must record an owner-approved reason.
4. The matrix is updated at the end of each sprint and before each milestone exit.