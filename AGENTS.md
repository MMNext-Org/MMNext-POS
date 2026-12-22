# AGENTS.md — MMNext POS

.NET 8 WinForms POS (DevExpress), Domain → Infrastructure → Application → WinForms. MySQL via Dapper; xUnit + Testcontainers. Single solution: `MMNextPOS.slnx`.

## Developer commands (repo root) — order matters

| Action | Command |
|--------|---------|
| Restore | `dotnet restore MMNextPOS.slnx` |
| Build | `dotnet build MMNextPOS.slnx --configuration Release` |
| Format check | `dotnet format MMNextPOS.slnx --verify-no-changes` |
| Unit tests | `dotnet test tests/MMNextPOS.Application.Tests/MMNextPOS.Application.Tests.csproj --configuration Release --no-build` |
| Integration tests | `dotnet test tests/MMNextPOS.Infrastructure.Tests/MMNextPOS.Infrastructure.Tests.csproj --configuration Release --no-build` (needs Docker + MySQL 8.0; CI-only on ubuntu-latest — blocked locally due to WSL Docker root requirement + NuGet package resolution) |
| Run app | `dotnet run --project src/MMNextPOS.WinForms/MMNextPOS.WinForms.csproj` |

CI order is restore → build → `format --verify-no-changes` → test. The format check is a hard gate.

## Toolchain & format

- .NET 8 SDK only. `net8.0` everywhere; WinForms is `net8.0-windows`. `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true`.
- **Toolchain gap on this machine:** only .NET 10 and .NET 11 RC runtimes/SDKs are installed — no .NET 8 runtime. Builds compile (target net8.0) but `dotnet test` fails with "You must install or update .NET to run this application" (missing `Microsoft.NETCore.App 8.0.0`). Install the .NET 8 runtime before running tests locally.
- `.editorconfig` sets `end_of_line = crlf`. An edit leaving bare LF in a `.cs` file fails the format gate with `ENDOFLINE`. Run `dotnet format MMNextPOS.slnx` to auto-fix, then re-verify. Markdown is LF and not covered by the gate.
- `DX1000` (DevExpress eval-license warning) is exempt (`<WarningsNotAsErrors>DX1000</WarningsNotAsErrors>`); not a build failure. CI writes `%APPDATA%\DevExpress\DevExpress_License.txt` = `evaluation` and passes `-p:DevExpressLicenseKey=evaluation`.
- DevExpress license: `DevExpress_License.txt` is gitignored and must never be committed (it was removed from tracking in 2026-12; rotate any key that was ever tracked). A clean checkout needs a local license file or `%APPDATA%\DevExpress\DevExpress_License.txt`, otherwise the WinForms build fails with `DX1001`. Long-term plan is migrating the WinForms layer off DevExpress to free/native controls.
- Finished plans/prompts/sprint docs live in `docs/archive/`; current docs in `docs/` (parity matrix in `docs/parity/`). Build/test log dumps (`build_*.txt`, `*_output.txt`) are gitignored — never commit them.

## Architecture rules

- Dependency graph: Domain ← Infrastructure ← Application ← WinForms. Business rules belong to Application, never to a form.
- New repo/service: register `Scoped` in `src/MMNextPOS.Application/DependencyInjection.cs` via `AddApplication(configuration)` — **not** `Program.cs`. Forms/list pages are `AddTransient` in `Program.cs`.
- UI derives from `AsyncFormBase` (owns `CancellationTokenSource`, exposes `CancellationToken`, `RunAsync(Func<CancellationToken,Task>)`). Never `.Result` / `.Wait()` on the UI thread.
- `ListPage<T, TService>` is the CRUD list-page base. Add module buttons via `AppendToolbarButton(text, onClick, xPosition, width)` — default `xPosition = 910`.
- `AsyncFormBase.OnShown` auto-localizes through `FormLocalizer`; don't hand-localize labels in new forms.
- Every DB call takes a `CancellationToken` and uses `IUnitOfWork` for the transaction boundary. All Dapper queries are parameterized; never concatenate user input. An audit-log row is written per write action.

## Database & migrations

- `DatabaseInitializer` creates the schema (`CREATE TABLE IF NOT EXISTS`).
- Migrations: `src/MMNextPOS.Infrastructure/Migrations/NNN_Name.sql`, embedded resources. Chain is `000`–`020` (21 files).
- **Adding a migration needs two edits:** create the `.sql` file *and* add an entry to the `knownMigrations` array in `MigrationRunner.LoadMigrations()` (~line 233). The runner hardcodes the list instead of scanning resources, so a new file alone is silently ignored.
- Migrations are idempotent and checksum-verified. `Allow User Variables=true` is required on the connection string (migrations use `SET @var` / `PREPARE`); the test fixture appends it automatically.

## Testing quirks

- Integration tests need Docker (`mysql:8.0` via Testcontainers). `UnitOfWorkTests` always provisions its own container.
- `tests/MMNextPOS.Infrastructure.Tests/xunit.runner.json` disables assembly and collection parallelization on purpose — do not enable it.
- Two local MySQL setups, don't mix: `docker-compose.yml` publishes on **3306** (db `mmnextpos_test`, root `testpassword`), while `run-docker-tests.ps1` publishes on **3307**, sets `MMNEXTPOS_CONNECTION_STRING`, then runs the infra suite plus `MigrationIdempotenceTests`.

## CI

- `.github/workflows/ci.yml`: Windows job (restore → build Release → format → Application unit tests) + Ubuntu job (Docker → pre-pull `mysql:8.0` → infra tests) + WiX MSI installer job (Windows, WiX 3.14). Integration tests run on `ubuntu-latest` because `windows-latest` has no Docker daemon.
- `.github/workflows/release.yml`: triggers on tag `v*.*.*`. GitVersion 5.x derives the version; publishes self-contained `win-x64` (single-file, `PublishTrimmed=false`) → ZIP → GitHub Release. Its test step runs `dotnet test MMNextPOS.slnx` (whole solution) on `windows-latest`.

## Config & environment

- `Program.LoadConfiguration()` reads `appsettings.json` from `Directory.GetCurrentDirectory()`, then `MMNEXTPOS_CONNECTION_STRING` overrides `ConnectionStrings:Default`. Fallback: `Server=localhost;Port=3306;Database=mmnextpos;User ID=root;` (no password).
- Serilog routes `ILogger<T>`. `Program.Main` starts a background HTTP health-check endpoint with its own `CancellationTokenSource`.
- `config/nvidia.env.example` declares `NVIDIA_API_BASE`, `NVIDIA_API_KEY`, and optional `NVIDIA_MODEL_*`. The router scripts the README describes (`tools/nvidia_router.py`, etc.) are **not present** — only `tools/schema_drift_audit.py` exists. Never hard-code or claim a model is free.

## Fonts

- Myanmar fonts live in `Fonts/Pyidaungsu-2.5.3_*.ttf` and reach output through explicit `<None Include>` entries in the WinForms csproj — adding a font requires a csproj edit.

## Stock operations wiring

- `StockEntryForm`, `StockIssueForm`, `StockAdjustmentForm` are `AddTransient` in `Program.cs` (edit forms section). From `ProductsListPage`, create each via `ActivatorUtilities.CreateInstance<StockEntryForm>(_serviceProvider, product)` to inject the focused product; after `DialogResult.OK`, call `await LoadAsync()`.
- `StockIssueForm` pre-checks `HasSufficientStockAsync` and blocks with a clear error on insufficient stock. `StockAdjustmentForm` `SpinEdit` allows negative values (`MinValue = -999999`); `ValidateForm` rejects only zero, so signed deltas are recordable.

## Conventions

- Naming: PascalCase types/methods, camelCase parameters, UPPER_SNAKE_CASE constants. Tests follow Arrange-Act-Assert.
- MySQL connections are opened per-operation (or via `using`); never keep static open connections.
- Self-contained publish: `dotnet publish src/MMNextPOS.WinForms/MMNextPOS.WinForms.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish`. MSI via WiX: `candle Installer.wxs && light -ext WixUIExtension Installer.wixobj -o MMNextPOS.msi`.

## Safety

- Present a plan (files to change, commands, tests, rollback) and get explicit approval before editing files or running mutating commands. Never commit secrets. Never `git reset --hard`, force-push, drop databases, or remove files without separate confirmation. For DB changes, show the SQL/migration plan before execution.
