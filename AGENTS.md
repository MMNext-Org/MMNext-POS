# AGENTS.md — MMNext POS

.NET 8 WinForms POS (DevExpress), layered Domain → Infrastructure → Application → WinForms. MySQL via Dapper; xUnit + Testcontainers.

## Solution & entrypoints

- `MMNextPOS.slnx` — 4 src + 2 test projects. The only solution; do not create another.
- `src/MMNextPOS.Domain` — POCO entities, domain exceptions (framework-independent)
- `src/MMNextPOS.Infrastructure` — Dapper/MySQL repos, `DatabaseInitializer`, `MigrationRunner`, `Migrations/*.sql`
- `src/MMNextPOS.Application` — service interfaces + business rules; **`DependencyInjection.cs` registers every repo and service**
- `src/MMNextPOS.WinForms` — UI + DI bootstrap (`Program.cs`, `MainForm.cs`, `AsyncFormBase.cs`, `ListPage.cs`)
- `tests/MMNextPOS.Application.Tests` — unit tests (Moq, no DB)
- `tests/MMNextPOS.Infrastructure.Tests` — integration tests (Testcontainers MySQL 8.0)
- `ResourceChecker/` — stray `net10.0` console app at repo root, **not in the solution** and never built by CI. Leave it out; it needs a .NET 10 SDK this project deliberately avoids.

## Developer commands (repo root)

| Action | Command |
|--------|---------|
| Restore | `dotnet restore MMNextPOS.slnx` |
| Build | `dotnet build MMNextPOS.slnx --configuration Release` |
| Format check | `dotnet format MMNextPOS.slnx --verify-no-changes` |
| Unit tests | `dotnet test tests/MMNextPOS.Application.Tests/MMNextPOS.Application.Tests.csproj --configuration Release` |
| Integration tests | `dotnet test tests/MMNextPOS.Infrastructure.Tests/MMNextPOS.Infrastructure.Tests.csproj --configuration Release` (needs Docker) |
| One test class | add `--filter "FullyQualifiedName~MigrationIdempotenceTests"` to either test command |
| Run app | `dotnet run --project src/MMNextPOS.WinForms/MMNextPOS.WinForms.csproj` |

**Order matters (mirrors CI):** restore → build → `format --verify-no-changes` → test.

**Format gotcha:** `.editorconfig` sets `end_of_line = crlf`. An edit that leaves bare LF in a `.cs` file fails the gate with `ENDOFLINE`. Run `dotnet format MMNextPOS.slnx` (no flag) to auto-fix, then re-verify. Markdown is LF in practice and is not covered by the gate.

## Toolchain

- .NET 8 SDK only. `net8.0` everywhere; WinForms is `net8.0-windows`. `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true` in all six projects.
- `DX1000` (DevExpress evaluation-license warning) appears on every local build and is **exempt**: `<WarningsNotAsErrors>DX1000</WarningsNotAsErrors>` in the WinForms csproj. It is not a build failure.
- CI additionally writes `%APPDATA%\DevExpress\DevExpress_License.txt` = `evaluation` and passes `-p:DevExpressLicenseKey=evaluation`. Real publishing needs a purchased license.
- **Do not** move the solution or CI to .NET 10 — `plan.md` §1 keeps .NET 8 as the baseline. Note `.github/agents/mmenxtpos-manus.agent.md` still says "CI uses dotnet SDK 10 preview"; that file is a legacy roadmap superseded by `plan.md`.

## Architecture rules

- Dependency graph (from the csproj files): Domain ← Infrastructure ← Application ← WinForms. Business rules belong to Application, never to a form.
- UI derives from `AsyncFormBase`, which owns a `CancellationTokenSource`, exposes `CancellationToken`, and provides `RunAsync(Func<CancellationToken,Task>)` for wait-cursor + error-dialog handling. Never `.Result` / `.Wait()` on the UI thread.
- `ListPage<T, TService>` is the base for CRUD list pages. Add module buttons via `AppendToolbarButton(text, onClick, xPosition, width)` — default `xPosition = 910` because the standard toolbar already occupies the left.
- `AsyncFormBase.OnShown` auto-localizes through `FormLocalizer` and re-localizes on `LanguageChanged`. Don't hand-localize labels in new forms.
- Every DB call takes a `CancellationToken` and uses `IUnitOfWork` for the transaction boundary.
- Repos and services are registered `Scoped` in `src/MMNextPOS.Application/DependencyInjection.cs` via `AddApplication(configuration)`; forms and list pages are `AddTransient` in `Program.cs`. **A new repo or service must be registered in `DependencyInjection.cs`, not `Program.cs`.**
- All Dapper queries are parameterized. Never concatenate user input into SQL.
- An audit-log row is written per write action.
- Myanmar fonts live in `Fonts/Pyidaungsu-2.5.3_*.ttf` and reach the output through explicit `<None Include>` entries in the WinForms csproj — adding a font requires a csproj edit.

## Configuration & environment

- `Program.LoadConfiguration()` reads `appsettings.json` from `Directory.GetCurrentDirectory()`, then lets `MMNEXTPOS_CONNECTION_STRING` override `ConnectionStrings:Default`. Fallback: `Server=localhost;Port=3306;Database=mmnextpos;User ID=root;` (no password).
- Serilog is configured from that same configuration, and `ILogger<T>` is routed through Serilog (`MigrationRunner` takes a typed logger).
- `Program.Main` starts a background HTTP health-check endpoint with its own `CancellationTokenSource`.
- `config/nvidia.env.example` declares `NVIDIA_API_BASE`, `NVIDIA_API_KEY`, and optional `NVIDIA_MODEL_{PLANNER,CODER,REVIEWER,FAST}`. **The router scripts the README describes (`tools/nvidia_router.py`, `tools/mmnextpos-agent/Invoke-MMNextPOSRouter.ps1`, `Install-MMNextPOSAgent.ps1`) are not present in this checkout** — only `tools/schema_drift_audit.py` exists. Never hard-code or claim a model is free without verifying your own account.

## Database & migrations

- `DatabaseInitializer` creates the schema (`CREATE TABLE IF NOT EXISTS`).
- Migrations live in `src/MMNextPOS.Infrastructure/Migrations/NNN_Name.sql` and are embedded resources (`<EmbeddedResource Include="Migrations\*.sql" />`). Current chain: `000`–`019` (20 files, last `019_SalesMoneyColumns.sql`).
- **Adding a migration needs two edits:** create the `.sql` file in `Migrations/` *and* add an entry to the `knownMigrations` array in `MigrationRunner.LoadMigrations()` (~line 233). The runner hardcodes the list instead of scanning resources, so a new file alone is silently ignored.
- Migrations are idempotent and checksum-verified. Do not hand-edit target rows during a migration incident.
- `Allow User Variables=true` is required on the connection string — migrations use `SET @var` / `PREPARE`. The test fixture appends it automatically.

## Testing quirks

- `MySqlContainerFixture`: when `MMNEXTPOS_CONNECTION_STRING` is set it uses that external MySQL instead of a container; otherwise it starts a throwaway `mysql:8.0` (db `mmnextpos_migration_test`, user/pass `test`/`test`). Either way Docker must be running — `UnitOfWorkTests` always provisions its own container.
- `tests/MMNextPOS.Infrastructure.Tests/xunit.runner.json` disables assembly and collection parallelization on purpose (one shared container; migration `007` alone runs 282 statements). Don't enable it to "speed up" the suite.
- Two different local MySQL setups — don't mix them: `docker-compose.yml` publishes on **3306** (db `mmnextpos_test`, root password `testpassword`, plus phpMyAdmin on 8080 and Mailhog on 1025/8025), while `run-docker-tests.ps1` publishes on **3307** to avoid clashing with a local MySQL, sets `MMNEXTPOS_CONNECTION_STRING`, then runs the infra suite plus `MigrationIdempotenceTests`. Script params: `-CleanUp`, `-KeepContainer`, `-MySqlVersion`, `-DatabaseName`, `-RootPassword`.
- CI runs integration tests on `ubuntu-latest` because `windows-latest` has no Docker daemon.

## CI

- `.github/workflows/ci.yml` — two jobs: **Windows** (restore → build Release → `format --verify-no-changes` → Application unit tests) and **Ubuntu** (`docker info` → pre-pull `mysql:8.0` with 3 retries → build the infra test graph → infra tests). `concurrency` cancels in-progress runs on the same ref.
- `.github/workflows/release.yml` — triggers on tag `v*.*.*` or manual dispatch. GitVersion 5.x derives the version; publishes self-contained `win-x64` (single-file, `PublishTrimmed=false`) → ZIP → GitHub Release. Its test step runs `dotnet test MMNextPOS.slnx` (whole solution) on `windows-latest`, unlike `ci.yml` which splits the jobs.
- The format check is a hard gate — run `dotnet format MMNextPOS.slnx` before pushing.

## Stock operations wiring

- `StockEntryForm`, `StockIssueForm`, `StockAdjustmentForm` are `AddTransient` in `Program.cs` (edit forms section).
- From `ProductsListPage`, create each via `ActivatorUtilities.CreateInstance<StockEntryForm>(_serviceProvider, product)` (same for issue/adjustment) to inject the focused product.
- After a dialog returns `DialogResult.OK`, call `await LoadAsync()` to refresh the grid and stock column.
- `StockIssueForm` pre-checks `HasSufficientStockAsync` and blocks with a clear error on insufficient stock.
- `StockAdjustmentForm` `SpinEdit` allows negative values (`MinValue = -999999`); `ValidateForm` rejects only zero, so signed deltas are recordable.
- `StockMovementService.AddAdjustmentMovementAsync` stores the signed quantity in the detail line — `InventoryService` then increments or decrements stock by sign.

## Safety rules (approval gate)

- Present a plan (files to change, commands, tests, rollback) and get explicit approval before editing files or running mutating commands.
- Never commit API keys, connection strings with passwords, tokens, or personal data.
- Never `git reset --hard`, force-push, drop databases, or remove files without separate confirmation.
- For database changes, show the SQL/migration plan before execution.

## Instruction sources

- `.github/AGENTS.md` — longer conventions file: build commands, pitfalls table, key-file map.
- `.github/agents/mmnextpos-{orchestrator,planner,reviewer,implementer}.agent.md` — Copilot agent profiles (plan → approve → implement → review).
- `plan.md` — authoritative roadmap; its §0 supersedes earlier status claims in that file.
- `docs/parity/FULL-POS-COMPLETION-PLAN.md` — WP0–WP13 work packages and acceptance criteria.
- `docs/parity/FULL-POS-AUDIT-2026-11-08.md` — authoritative gap audit, findings F-01–F-21.
- `docs/baseline/BUILD-TEST-BASELINE.md` — build/test counts, migration count.
- `docs/risks/` — incident runbooks (R3 migration, R4 transaction, R11 recovery).
- `README.md` — setup and agent workflow. **Stale in places:** it references `tools/nvidia_router.py`, `Install-MMNextPOSAgent.ps1`, and `.claude/AGENTS.md`, none of which exist here.
