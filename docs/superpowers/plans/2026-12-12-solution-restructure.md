# Solution restructure: per-database persistence, CI checks and integration tests — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the single hand-edited EF Core migration with per-database provider projects (SQLite, SQL Server) run by a fault-tolerant background migration service, keep the same four NuGet packages (checked in CI), and prove it all with integration tests on SQLite and SQL Server.

**Architecture:** Infrastructure owns `PageSpeedOptimizerDbContext`, an internal provider interface, a selector keyed on Umbraco's connection string provider name, a persistence state and a `BackgroundService` that migrates once Umbraco is at `RuntimeLevel.Run`. Two non-packable projects (`Persistence.Sqlite`, `Persistence.SqlServer`) each register their provider and carry their own generated migrations; the main package bundles their DLLs. Everything follows `C:\forks\umbraco-page-not-found-tracker` ("the Tracker") unless stated.

**Tech Stack:** .NET 10, Umbraco 18 (`[18.1.1,19.0.0)`), EF Core 10 via `Umbraco.Cms.Persistence.EFCore`, NUnit + Moq, `Umbraco.Cms.Tests.Integration`, GitHub Actions, PowerShell 7 scripts.

**Spec:** `docs/superpowers/specs/2026-12-12-solution-restructure-design.md`

## Global Constraints

- Four packages, unchanged IDs: `Umbraco.Community.PagespeedOptimizer`, `.Core`, `.Infrastructure`, `.BackOffice`. The two persistence projects are `IsPackable=false`.
- Migration ID `20260630132738_InitialCreate` in **both** provider projects; history table stays EF's default `__EFMigrationsHistory`.
- Table `PageSpeedOptimizer_MediaExceptions`, PK `PK_PageSpeedOptimizer_MediaExceptions`; columns `Id`, `MediaKey` (Guid), `Quality` (int), `ForceWebp` (bool), all non-null. SQL Server types `uniqueidentifier`/`int`/`bit`, SQLite `TEXT`/`INTEGER`/`INTEGER`. (17.2.0 shipped the same migration without explicit types, which EF resolves to the same provider defaults — so all shipped versions have this schema.)
- No custom providers: the provider interface, selector, providers, their composers and the DbContext are `internal`. The only new public type is the exception in Task 4.
- Provider names: `Umbraco.Cms.Core.Constants.ProviderNames.SQLLite` (`Microsoft.Data.Sqlite`) and `.SQLServer` (`Microsoft.Data.SqlClient`).
- StyleCop warnings-as-errors; XML docs on public and internal members; copyright header on every C# file, generated migrations included:
  `// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.`
- `using` directives outside the namespace.
- Test env vars: `PSO_SQLSERVER_CONNECTION` (server-level connection string, no database), `PSO_REQUIRE_SQLSERVER` (`true` in CI).
- Main package depends on `.Infrastructure` with the exact range `[<version>]`.
- Work on branch `feature/solution-restructure`, cut from `origin/develop` (which already contains the v18 work). One PR into `develop`.

## Review Focus

1. **Install wizard / fresh unattended install:** the runtime sits at `Install` (and the connection string may not exist yet) and later reaches `Run` without a restart. Expect the migration to run once `Run` is reached, reading the connection string at that moment (`IOptionsMonitor.CurrentValue`). Test in Task 3.
2. **Backoffice request during startup while the migration is still `Pending`:** expect the service to wait for the outcome, not to query a table that does not exist yet. Test in Task 4.
3. **Distributed cache refresh while persistence is `Unavailable`:** `MediaExceptionCache.RebuildAsync` must not throw; the cache is empty and image URLs use the global settings. Test in Task 3.
4. **Existing site upgrading with media exceptions already stored:** rows survive and nothing is re-applied, on both databases. Test in Task 6.
5. **Site consuming the packed NuGet packages rather than project references:** the bundled provider composers must be discovered, otherwise the site silently has no provider. Package content asserted in Task 5; a smoke install from the packed nupkgs in Task 9.

---

### Task 1: Branch, design doc and solution folders

**Files:**
- Modify: `src/Umbraco.Community.PagespeedOptimizer.slnx`
- Add: `docs/superpowers/specs/2026-12-12-solution-restructure-design.md`, this plan

- [ ] **Step 1:** `git switch -c feature/solution-restructure origin/develop` (bring the uncommitted spec and plan along; they are untracked).
- [ ] **Step 2:** Group the `.slnx` projects into `<Folder Name="/code/">`, `<Folder Name="/test/">`, `<Folder Name="/test-sites/">` as in the Tracker's `src/Umbraco.Community.PageNotFoundTracker.slnx`. Keep `/_BuildProps/`.
- [ ] **Step 3:** Run `dotnet restore src/ && dotnet build -c Release --no-restore src/`. Expected: build succeeded, 0 warnings.
- [ ] **Step 4:** Commit: `chore: group solution projects into code, test and test-sites folders` (spec and plan in the same commit, or a preceding `docs:` commit).

### Task 2: Provider abstraction and selector

**Files:**
- Create: `src/code/Umbraco.Community.PagespeedOptimizer.Infrastructure/Persistence/Providers/IPageSpeedOptimizerDatabaseProvider.cs`
- Create: `src/code/Umbraco.Community.PagespeedOptimizer.Infrastructure/Persistence/Providers/DatabaseProviderSelector.cs`
- Modify: `src/code/Umbraco.Community.PagespeedOptimizer.Infrastructure/Extensions/UmbracoBuilderExtensions.cs` (`AddMediaExceptionPersistence`)
- Modify: `src/code/Umbraco.Community.PagespeedOptimizer.Infrastructure/Umbraco.Community.PagespeedOptimizer.Infrastructure.csproj` (InternalsVisibleTo)
- Test: `src/test/Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests/Persistence/Providers/DatabaseProviderSelectorTests.cs`

**Interfaces:**
- Produces:
  - `internal interface IPageSpeedOptimizerDatabaseProvider { string ProviderName { get; } void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString); }`
  - `internal sealed class DatabaseProviderSelector(IEnumerable<IPageSpeedOptimizerDatabaseProvider> providers) { IPageSpeedOptimizerDatabaseProvider? Select(string? providerName); }` — registered as singleton.
  - Infrastructure `InternalsVisibleTo`: `Umbraco.Community.PagespeedOptimizer.Persistence.Sqlite`, `...Persistence.SqlServer`, `...Integration.Tests` (`...Infrastructure.Tests` and `DynamicProxyGenAssembly2` already come from `Directory.Build.props`).

- [ ] **Step 1: Write the failing tests** (`DatabaseProviderSelectorTests`, providers as Moq mocks with `ProviderName` set):
  - `Select_Returns_Provider_Matching_Name_Case_Insensitive`: providers `Microsoft.Data.Sqlite`, `Microsoft.Data.SqlClient`; `Select("microsoft.data.sqlclient")` is the SQL Server one.
  - `Select_Returns_Null_For_Unknown_Name`: `Select("Npgsql")` is `null`.
  - `Select_Returns_Null_For_Null_Or_Empty`: `Select(null)` and `Select("")` are `null`.
  - `Select_Returns_Last_Registered_When_Names_Collide`.
- [ ] **Step 2:** Run `dotnet test src/test/Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests --filter DatabaseProviderSelectorTests`. Expected: build fails (types missing).
- [ ] **Step 3:** Implement the interface and selector (as the Tracker's `TrackingDatabaseProviderSelector`). In `AddMediaExceptionPersistence`, register the selector and replace `optionsBuilder.UseDatabaseProvider(providerName, connectionString)` with `serviceProvider.GetRequiredService<DatabaseProviderSelector>().Select(providerName)?.ConfigureDbContext(optionsBuilder, connectionString)` (the first lambda parameter of the existing `AddUmbracoDbContext` overload is the service provider). Keep `shareUmbracoConnection: true`. Leave `RunMediaExceptionsMigration` and the old migrations in place for now.
- [ ] **Step 4:** Run the selector tests and the whole Infrastructure test project. Expected: all pass.
- [ ] **Step 5:** Commit: `feat: select the media exceptions database provider by Umbraco's provider name`.

### Task 3: Provider projects, migrations, tooling, persistence state and migration service

One reviewable unit: after this task the site migrates through the new projects and the old path is gone.

**Files:**
- Create: `src/code/Umbraco.Community.PagespeedOptimizer.Persistence.Sqlite/` — `.csproj`, `SqliteDatabaseProvider.cs`, `SqlitePersistenceComposer.cs`, `DesignTimeDbContextFactory.cs`, `Migrations/20260630132738_InitialCreate.cs`, `Migrations/20260630132738_InitialCreate.Designer.cs`, `Migrations/PageSpeedOptimizerDbContextModelSnapshot.cs`
- Create: the same set under `src/code/Umbraco.Community.PagespeedOptimizer.Persistence.SqlServer/` (`SqlServerDatabaseProvider.cs`, `SqlServerPersistenceComposer.cs`)
- Create: `src/code/Umbraco.Community.PagespeedOptimizer.Infrastructure/Persistence/PersistenceStatus.cs`, `PersistenceState.cs`, `MediaExceptionMigrationService.cs`
- Create: `scripts/add-migration.ps1`, `scripts/check-pending-model-changes.ps1`, `.config/dotnet-tools.json`
- Delete: `src/code/Umbraco.Community.PagespeedOptimizer.Infrastructure/Persistence/Migrations/` (3 files), `Persistence/Notifications/RunMediaExceptionsMigration.cs`, `Caching/Notifications/RebuildMediaExceptionCacheOnStartup.cs`, and its test `RebuildMediaExceptionCacheOnStartupTests.cs`
- Modify: `src/.editorconfig`, `src/Umbraco.Community.PagespeedOptimizer.slnx`, `UmbracoBuilderExtensions.cs`, `Caching/MediaExceptionCache.cs`, `test-sites/Website-V18/Website-V18.csproj`, `src/test/Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests/*.csproj`
- Test: `src/test/Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests/Persistence/Providers/ProviderTests.cs`, `.../Persistence/MediaExceptionMigrationServiceTests.cs`, `.../Persistence/PersistenceStateTests.cs`, additions to `.../Caching/MediaExceptionCacheTests.cs`

**Interfaces:**
- Consumes: `IPageSpeedOptimizerDatabaseProvider`, `DatabaseProviderSelector` (Task 2); `IMediaExceptionCache.RebuildAsync()`.
- Produces:
  - `internal sealed class SqliteDatabaseProvider` (`ProviderName` = `Constants.ProviderNames.SQLLite`) and `internal sealed class SqlServerDatabaseProvider` (`Constants.ProviderNames.SQLServer`); `ConfigureDbContext` calls `UseSqlite` / `UseSqlServer` with `.MigrationsAssembly(<own assembly name>)` and no `MigrationsHistoryTable` call.
  - `[ComposeBefore(typeof(InfrastructureComposer))] internal sealed class SqlitePersistenceComposer / SqlServerPersistenceComposer : IComposer` — `builder.Services.AddSingleton<IPageSpeedOptimizerDatabaseProvider, …>()`.
  - `internal enum PersistenceStatus { Pending, Available, Unavailable }`
  - `internal sealed class PersistenceState { PersistenceStatus Status { get; } Task<bool> WaitUntilReadyAsync(CancellationToken cancellationToken); void SetAvailable(); void SetUnavailable(); }` — singleton; as the Tracker's `TrackingPersistenceState`.
  - `internal sealed class MediaExceptionMigrationService : BackgroundService` — ctor `(IRuntimeState, PersistenceState, DatabaseProviderSelector, IOptionsMonitor<ConnectionStrings>, IServiceProvider, IMediaExceptionCache, IOptions<PageSpeedOptimizerSettings>, TimeProvider, ILogger<MediaExceptionMigrationService>)`; `internal Func<PageSpeedOptimizerDbContext, CancellationToken, Task> MigrateAsync { get; set; }` (default `db.Database.MigrateAsync(ct)`), as the Tracker's `TrackingMigrationService`.
  - Persistence projects: `InternalsVisibleTo` `...Infrastructure.Tests` and `...Integration.Tests`.

- [ ] **Step 1: Create the two projects** as the Tracker's `Persistence.Sqlite` / `.SqlServer` csproj files (`IsPackable=false`, reference Infrastructure, `Microsoft.EntityFrameworkCore.Design` `PrivateAssets=all`). Add them to the `/code/` folder of the `.slnx`. Add `.config/dotnet-tools.json` with `dotnet-ef` pinned to the EF Core version restored by `Umbraco.Cms.Persistence.EFCore` (check `packages.lock.json`; the Tracker pins `10.0.12`).
- [ ] **Step 2: Write the failing tests** in `ProviderTests` (Infrastructure.Tests references both projects):
  - `Sqlite_Provider_Name_Is_Umbraco_Sqlite_Name` / `SqlServer_Provider_Name_Is_Umbraco_SqlServer_Name`.
  - `ConfigureDbContext_Uses_Own_Assembly_For_Migrations` (per provider): `RelationalOptionsExtension.Extract(options.Options).MigrationsAssembly` equals the provider's assembly name.
  - `Both_Providers_Have_Only_The_Shipped_InitialCreate`: in each provider assembly, the IDs from `[Migration]` attributes are exactly `["20260630132738_InitialCreate"]`.
  - `Composers_Register_Their_Provider`: composing each composer into a `ServiceCollection` registers one `IPageSpeedOptimizerDatabaseProvider` of the expected type.
- [ ] **Step 3:** Run them. Expected: fail (types missing).
- [ ] **Step 4: Implement providers, composers and `DesignTimeDbContextFactory`** (as the Tracker; SQLite factory uses `Data Source=:memory:`, SQL Server factory a dummy `Server=.;Database=design` string — no connection is opened).
- [ ] **Step 5: Generate the migrations.** Copy the Tracker's `scripts/add-migration.ps1` and `scripts/check-pending-model-changes.ps1`, with the provider list changed to the two new project names. Run `pwsh scripts/add-migration.ps1 -Name InitialCreate`. Then, in each project, rename the generated `<timestamp>_InitialCreate*.cs` files to `20260630132738_InitialCreate*.cs` and set the Designer attribute to `[Migration("20260630132738_InitialCreate")]`. Compare each generated `Up()` with the Global Constraints schema (types, nullability, PK name); they must match.
- [ ] **Step 6:** Add to `src/.editorconfig`, as the Tracker: `[code/*.Persistence.*/Migrations/*.cs]` / `generated_code = true`. Delete the old Infrastructure `Persistence/Migrations/` folder.
- [ ] **Step 7:** Run `pwsh scripts/check-pending-model-changes.ps1`. Expected: `No pending model changes.` Run the `ProviderTests`. Expected: pass.
- [ ] **Step 8: Write the failing tests** for state, service and cache:
  - `PersistenceStateTests`: starts `Pending`; `SetAvailable` → `Available` and `WaitUntilReadyAsync` returns `true`; `SetUnavailable` → `Unavailable` and returns `false`.
  - `MediaExceptionMigrationServiceTests` (FakeTimeProvider or short polling, mocked `IRuntimeState`, `IDbContextFactory<PageSpeedOptimizerDbContext>` returning an InMemory context, `MigrateAsync` replaced):
    - `Waits_Until_Runtime_Is_Run_Then_Migrates_Once` — level `Install` then `Run`; `MigrateAsync` called exactly once, only after `Run`; the connection string provider name is read after `Run` (Review Focus 1).
    - `Sets_Available_And_Rebuilds_Cache_After_Successful_Migration` — `RebuildAsync` called once, after `MigrateAsync`.
    - `Unknown_Provider_Sets_Unavailable_And_Logs_Error_When_Image_Optimization_Enabled` / `…_Logs_Warning_When_Disabled`; `MigrateAsync` and `RebuildAsync` never called.
    - `Failed_Migration_Sets_Unavailable_And_Logs_Error`; `RebuildAsync` not called; no exception escapes `ExecuteAsync`.
    - `Failed_Cache_Rebuild_Keeps_Available_And_Logs_Error`.
  - `MediaExceptionCacheTests`: `RebuildAsync_When_Persistence_Unavailable_Stores_Empty_Map_Without_Querying` — repository mock never called, `GetByImageUrl` returns `null`, no exception (Review Focus 3). `RebuildAsync_When_Pending_Waits_For_Ready`.
- [ ] **Step 9:** Run them. Expected: fail.
- [ ] **Step 10: Implement** `PersistenceStatus`, `PersistenceState`, `MediaExceptionMigrationService` (log messages prefixed `Page Speed Optimizer:`; error level for a missing provider when `ImageOptimization.Enabled`, else warning). `MediaExceptionCache` takes `PersistenceState`: `RebuildAsync` awaits `WaitUntilReadyAsync` and inserts an empty map without touching the repository when it returns `false`. In `UmbracoBuilderExtensions`: register `TimeProvider.System` with `TryAddSingleton`, `PersistenceState` as singleton, `AddHostedService<MediaExceptionMigrationService>()`; remove the `RunMediaExceptionsMigration` and `RebuildMediaExceptionCacheOnStartup` registrations and delete those classes and the old startup test.
- [ ] **Step 11:** Add `ProjectReference`s to both persistence projects in `test-sites/Website-V18/Website-V18.csproj` (the main project's references will be `PrivateAssets=all` after Task 5, as in the Tracker's test site).
- [ ] **Step 12:** Run `dotnet build -c Release src/` (0 warnings) and `dotnet test src/test/Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests`. Expected: all pass. Start `test-sites/Website-V18` once against its existing SQLite database: it starts, the log shows no migration error, an existing media exception still applies to its image URL.
- [ ] **Step 13:** Commit: `feat: per-database EF migrations run by a background migration service`.

### Task 4: Management API while persistence is not available

**Files:**
- Create: `src/code/Umbraco.Community.PagespeedOptimizer.Core/Services/MediaExceptionStorageUnavailableException.cs`
- Modify: `src/code/Umbraco.Community.PagespeedOptimizer.Infrastructure/Services/MediaExceptionService.cs`
- Modify: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice/Controllers/MediaExceptionManagementApiController.cs`
- Test: `src/test/Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests/Services/MediaExceptionServiceTests.cs`, `src/test/Umbraco.Community.PagespeedOptimizer.BackOffice.Tests/Controllers/MediaExceptionManagementApiControllerTests.cs`

**Interfaces:**
- Consumes: `PersistenceState` (Task 3).
- Produces: `public sealed class MediaExceptionStorageUnavailableException : Exception` (standard three constructors). The one new public type; BackOffice only references Core, so the signal has to live there.

- [ ] **Step 1: Write the failing tests:**
  - Service: `Every_Method_Throws_StorageUnavailable_When_Persistence_Unavailable` (repository never called); `Methods_Wait_While_Pending_Then_Query` — state `Pending`, call `GetByMediaKeyAsync`, then `SetAvailable()`; the call completes with the repository result (Review Focus 2).
  - Controller: for `CreateMediaException`, `UpdateMediaException`, `DeleteMediaException`, `GetByMediaKey`: service mock throws the exception → result is `ObjectResult` with `StatusCode == 503` and a `ProblemDetails` whose `Title` is `Media exceptions are unavailable`. `GetDefaultValues` unaffected.
- [ ] **Step 2:** Run them. Expected: fail.
- [ ] **Step 3: Implement.** `MediaExceptionService` takes `PersistenceState`; each method first `await`s a private `EnsureAvailableAsync(ct)` that throws when `WaitUntilReadyAsync` returns `false`. Controller: catch the exception in the four actions (or one private helper) and return `this.StatusCode(StatusCodes.Status503ServiceUnavailable, new ProblemDetails { Title = "Media exceptions are unavailable", Detail = "The Page Speed Optimizer could not prepare its database table. See the log for details." })`; add `[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]` to those actions.
- [ ] **Step 4:** Run both test projects. Expected: pass.
- [ ] **Step 5:** Commit: `feat: answer 503 from the media exception API while its storage is unavailable`.

The new response type changes the OpenAPI document; regenerating the TypeScript client is **not** part of this round (no client changes). Note it in the PR description.

### Task 5: Packaging and package content check

**Files:**
- Modify: `src/code/Umbraco.Community.PagespeedOptimizer/Umbraco.Community.PagespeedOptimizer.csproj`
- Modify: `test-sites/Website-V18/Website-V18.csproj` (only if it packs; see Step 3)
- Create: `.github/scripts/check-package.ps1`

**Interfaces:**
- Produces: `check-package.ps1 -PackageDirectory <dir>`; exits non-zero with a message naming what is wrong.

- [ ] **Step 1:** In the main csproj: reference both persistence projects with `PrivateAssets="all"`; add a target in `TargetsForTfmSpecificContentInPackage` (modelled on the Tracker's `BundleReferencedProjectAssemblies`) that adds **only** the two persistence assemblies and their `.xml` docs to `lib/$(TargetFramework)/` (filter `@(ReferencePath)` on the two project file names); pin the Infrastructure dependency with a target after `_GetProjectReferenceVersions` that sets `ProjectVersion="[%(ProjectVersion)]"` on the `_ProjectReferencesWithVersions` item for `Umbraco.Community.PagespeedOptimizer.Infrastructure`. Comment both targets in the csproj as the Tracker does.
- [ ] **Step 2: Write `check-package.ps1`** (modelled on the Tracker's). It reads every `*.nupkg` except `*.snupkg` in `-PackageDirectory` and fails unless:
  - the IDs are exactly the four package IDs;
  - the main package has `lib/net10.0/Umbraco.Community.PagespeedOptimizer.Persistence.Sqlite.dll` and `...Persistence.SqlServer.dll`;
  - the main nuspec has no dependency whose id contains `Persistence`, depends on `.BackOffice`, and depends on `.Infrastructure` with version exactly `[<main package version>]`;
  - the BackOffice package contains `staticwebassets/App_Plugins/` with `umbraco-package.json` and an `entry-point.js`, and no file under it contains `localhost`. (Read the BackOffice nupkg once to confirm the actual static asset paths before writing the assertion.)
- [ ] **Step 3:** Run `npm ci && npm run build` in the BackOffice.Client folder, `dotnet build -c Release src/`, `dotnet pack -c Release --no-build src/ -o artifacts/nuget`, then `pwsh .github/scripts/check-package.ps1 -PackageDirectory artifacts/nuget`. Expected: pass. If a `Website-V18` package appears, set `<IsPackable>false</IsPackable>` in its csproj and repeat. Then break it once on purpose (remove the bundling target) and confirm the script fails naming the missing DLL; restore. Add `artifacts/` to `.gitignore` if not ignored.
- [ ] **Step 4:** Commit: `build: bundle the persistence providers into the main package and check package content`.

### Task 6: Integration test project and persistence tests on both databases

**Files:**
- Create: `src/test/Umbraco.Community.PagespeedOptimizer.Integration.Tests/` — `.csproj`, `appsettings.Tests.json`, `GlobalSetup.cs`
- Create: `.../Persistence/MediaExceptionDatabase.cs` (enum `Sqlite`, `SqlServer`), `SqlServerTestDatabase.cs`, `MediaExceptionDatabaseFixture.cs`, `TestEfCoreScopeProvider.cs`, `MigrationTests.cs`, `RepositoryTests.cs`
- Modify: `src/Directory.Packages.props` (`Umbraco.Cms.Tests.Integration`, `Microsoft.Data.SqlClient` if not transitive), `.slnx` (`/test/` folder)

**Interfaces:**
- Consumes: providers (Task 3), `PageSpeedOptimizerDbContext`, `MediaExceptionRepository`.
- Produces: `MediaExceptionDatabaseFixture` (abstract, `[TestFixtureSource]` over both databases) with `protected string ConnectionString`, `protected IPageSpeedOptimizerDatabaseProvider Provider`, `protected Task<string> CreateEmptyDatabaseAsync()`, `protected PageSpeedOptimizerDbContext CreateContext(string connectionString)`.

- [ ] **Step 1: Scaffold** the project as the Tracker's Integration.Tests csproj (`Umbraco.Cms.Tests.Integration`; `NUnit` `VersionOverride="3.14.0"`; deps.json copy target; `appsettings.Tests.json` with `DatabaseType: SQLite`; references to Infrastructure, BackOffice, the main project and **both** persistence projects). `Umbraco.Cms.Tests.Integration` version in `Directory.Packages.props`: the 18.x the test site uses (`[18.1.1,19.0.0)` floor, as the other Umbraco packages). Add to the `/test/` folder. Run `dotnet build`. Expected: 0 warnings.
- [ ] **Step 2: Fixture.** Copy the Tracker's `SqlServerTestDatabase` and `TrackingDatabaseFixture` shapes with: env vars `PSO_SQLSERVER_CONNECTION` / `PSO_REQUIRE_SQLSERVER`, database prefix `pso_test_`, SQLite temp file `pso_test_<guid>.sqlite.db` with `Pooling = false`, ignore message `Set PSO_SQLSERVER_CONNECTION to run the SQL Server persistence tests (see CLAUDE.md).` `TestEfCoreScopeProvider` implements `IEFCoreScopeProvider<PageSpeedOptimizerDbContext>`; its scope runs `ExecuteWithContextAsync` against a context from the fixture's connection string and `Complete()` is a no-op; members the repository does not use throw `NotSupportedException`.
- [ ] **Step 3: Write the tests** (all run for both databases):
  - `MigrationTests.Fresh_Database_Creates_Table_And_Records_InitialCreate`: after `MigrateAsync`, `GetAppliedMigrationsAsync()` is `["20260630132738_InitialCreate"]`, and inserting and reading back a `MediaException` works.
  - `MigrationTests.Fresh_Database_Has_Expected_Column_Types`: query `INFORMATION_SCHEMA.COLUMNS` (SQL Server) / `pragma_table_info('PageSpeedOptimizer_MediaExceptions')` (SQLite) and assert the Global Constraints types and non-null.
  - `MigrationTests.Upgrade_From_Shipped_Schema_Applies_Nothing_And_Keeps_Rows` (Review Focus 4): in an empty database, create `__EFMigrationsHistory` and the table with raw SQL exactly as the shipped migration left them, insert history row (`20260630132738_InitialCreate`, `10.0.6`) and one media exception; `MigrateAsync` succeeds; `GetPendingMigrationsAsync()` is empty; the row is unchanged.
  - `MigrationTests.Migrating_Twice_Is_Harmless`.
  - `RepositoryTests` through `MediaExceptionRepository` + `TestEfCoreScopeProvider`: `Create_Then_Get_By_Id`, `Get_By_Media_Key`, `Get_All`, `Update_Changes_Quality_And_ForceWebp`, `Delete_Removes_Row`, `Delete_Unknown_Id_Does_Nothing`.
- [ ] **Step 4:** Run `dotnet test src/test/Umbraco.Community.PagespeedOptimizer.Integration.Tests`. Expected: SQLite cases pass, SQL Server cases ignored. If Docker or a SQL Server is available locally, also run with `PSO_SQLSERVER_CONNECTION` set (e.g. `Server=localhost,1433;User Id=sa;Password=<test-only>;TrustServerCertificate=True`): all pass. Otherwise CI (Task 8) is where they first run; say so in the PR.
- [ ] **Step 5:** Commit: `test: integration tests for media exception persistence on SQLite and SQL Server`.

### Task 7: Boot integration tests (SQLite)

**Files:**
- Create: `src/test/Umbraco.Community.PagespeedOptimizer.Integration.Tests/PackageBootTests.cs`, `NoProviderBootTests.cs`

**Interfaces:**
- Consumes: `PersistenceState`, `IMediaExceptionCache`, `IMediaExceptionService`, `MediaExceptionManagementApiController`.

- [ ] **Step 1: Write the tests** (`UmbracoIntegrationTest`, `NewSchemaPerTest`, as the Tracker's `PackageBootTests`):
  - `Umbraco_Boots_With_Package_And_Both_Provider_Composers`: runtime `Run`; composers include `...Infrastructure.InfrastructureComposer`, `...Persistence.Sqlite.SqlitePersistenceComposer`, `...Persistence.SqlServer.SqlServerPersistenceComposer`.
  - `Persistence_Becomes_Available_And_Service_Round_Trips`: `await WaitUntilReadyAsync` is `true`; create a media exception through `IMediaExceptionService` (real Umbraco EF scope) and read it back by media key.
  - `NoProviderBootTests` (override `ConfigureTestServices`/`CustomTestSetup` to remove every `IPageSpeedOptimizerDatabaseProvider` registration): runtime still `Run`; state ends `Unavailable`; an error is logged; `IMediaExceptionCache.GetByImageUrl(<any url>)` is `null`; the controller's `GetByMediaKey` returns 503.
- [ ] **Step 2:** Run them. Expected: pass (they exercise code from Tasks 3–4; if one fails, fix the code, not the test).
- [ ] **Step 3:** Commit: `test: boot tests for the package with and without a database provider`.

### Task 8: Workflows

**Files:**
- Modify: `.github/workflows/pr-validation.yml`, `.github/workflows/beta-release.yml`, `.github/workflows/release.yml`

- [ ] **Step 1:** In `pr-validation.yml`, as the Tracker's: add `services: mssql` (`mcr.microsoft.com/mssql/server:2022-latest`, `ACCEPT_EULA: 'Y'`, SA password literal `PsoTest-only1!` with a comment that it is test-only, port 1433, the Tracker's `sqlcmd` health check); after `Build` add `Check pending model changes` (`shell: pwsh`, `run: ./scripts/check-pending-model-changes.ps1`); give `Test` the env `PSO_SQLSERVER_CONNECTION: 'Server=localhost,1433;User Id=sa;Password=PsoTest-only1!;TrustServerCertificate=True'` and `PSO_REQUIRE_SQLSERVER: 'true'`; add `Pack` (`dotnet pack -c Release --no-restore --no-build --output ${{ github.workspace }}/nuget`, `working-directory: src/`) and `Check package content` (`./.github/scripts/check-package.ps1 -PackageDirectory "${{ github.workspace }}/nuget"`).
- [ ] **Step 2:** Make `beta-release.yml` and `release.yml` run the same service, pending-model check, test env and package check (after their existing pack step, before upload/push). Publishing steps, targets and secrets unchanged.
- [ ] **Step 3:** Validate the YAML (`actionlint` if available, else a careful read against the Tracker's file). The real check is the PR run: SQL Server cases must show as passed, not ignored.
- [ ] **Step 4:** Commit: `ci: SQL Server integration tests, pending model check and package check`.

### Task 9: CLAUDE.md and final verification

**Files:**
- Modify: `CLAUDE.md`

- [ ] **Step 1:** Update `CLAUDE.md`: the two persistence projects in the structure; the Integration.Tests project; replace the migration-at-startup description with the provider/selector/state/migration-service architecture (internal only, no custom providers, cache rebuilt after migration, 503 while unavailable); "add a migration: `pwsh scripts/add-migration.ps1 -Name <Name>`"; "never change or re-ID `20260630132738_InitialCreate`"; "SQL Server tests: set `PSO_SQLSERVER_CONNECTION` (server-level), otherwise they are ignored"; the main package bundles the persistence DLLs and pins `.Infrastructure`; the test site references the persistence projects directly.
- [ ] **Step 2: Full verification:** client `npm ci && npm run build`; `dotnet restore src/`; `dotnet build -c Release --no-restore src/` (0 warnings); `pwsh scripts/check-pending-model-changes.ps1`; `dotnet test -c Release --no-build src/`; `dotnet pack` + `check-package.ps1`.
- [ ] **Step 3: Packed-package smoke test** (Review Focus 5): in a scratch folder outside the repo, create a site from the Umbraco 18 template with SQLite unattended install, add a `nuget.config` with the `artifacts/nuget` folder as a source, install `Umbraco.Community.PagespeedOptimizer` at the packed version, run it: the log shows the migration ran and the `PageSpeedOptimizer_MediaExceptions` table exists. Delete the scratch site afterwards.
- [ ] **Step 4:** Commit: `docs: describe the per-database persistence in CLAUDE.md`. Open the PR into `develop` (the PR description lists: the 503 response not yet reflected in the generated TS client; whether SQL Server tests ran locally).
