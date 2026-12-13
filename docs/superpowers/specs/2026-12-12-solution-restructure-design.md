# Solution restructure: per-database persistence, CI checks and integration tests — design

Date: 2026-12-12
Reference repo: `C:\forks\umbraco-page-not-found-tracker` (called "the Tracker" below). Where this document says
"as the Tracker", read the named file there before writing the equivalent here.

## Intent

Dave's newer packages (the Tracker, and the OEmbed Picker after its restructure) share one foundation. This repo
already has most of the layout (`src/code`, `src/test`, `test-sites/`, `_BuildProps`, central package versions,
StyleCop), but its persistence is a single hand-edited EF Core migration inside Infrastructure that branches on
`migrationBuilder.ActiveProvider`, it runs that migration inline at startup, CI only builds and runs unit tests, and
nothing proves the migration works on a real SQL Server or survives an upgrade.

This round brings the persistence and the safety net up to the Tracker's standard, so later work (the
media-item Save hook and the side-by-side preview, both separate pieces after this one) lands on a verified base.

Success: one PR in which the media exceptions table is created by per-database EF migrations, existing sites
upgrade without noticing, a database problem never stops a site, the same four NuGet packages come out (now
checked by CI), and integration tests prove all of that on SQLite and on SQL Server.

## Goals

1. Solution folders in the `.slnx` as the Tracker: `/code/`, `/test/`, `/test-sites/` (plus the existing `/_BuildProps/`).
2. Persistence split per database, as the Tracker: a provider abstraction, `Persistence.Sqlite` and
   `Persistence.SqlServer` projects with their own generated migrations, provider chosen from Umbraco's connection
   string provider name, migrations run by a background service that switches the feature off instead of failing.
3. Tooling as the Tracker: `scripts/add-migration.ps1`, `scripts/check-pending-model-changes.ps1`,
   `.config/dotnet-tools.json` (dotnet-ef), `.editorconfig` generated-code rule for provider migrations,
   `.gitattributes` if needed for line endings of generated files.
4. CI: pending-model check, `dotnet pack` and a package content check on every PR, SQL Server service for the
   integration tests; beta and release workflows run the same checks before publishing.
5. A new integration test project that proves the persistence on SQLite and SQL Server, including the upgrade path.

## Non-goals

- Still **four packages**, same IDs, same dependencies between them (Dave's decision). No switch to the Tracker's
  single bundled package.
- No change to the table `PageSpeedOptimizer_MediaExceptions`, its columns, or the `MediaException` model.
- No E2E tests, Vitest, public `docs/` set or README rewrite in this round.
- No backoffice client changes. The media-item Save hook and the side-by-side preview are later pieces.
- No Umbraco version change; no work on `test-sites/Website-V17` (stays outside the solution).
- No version bump of the packages as part of this design (release is a separate decision).

## Anti-goals (failure even if it "works")

- A site on 17.2.x or 18.0.0 with existing media exceptions fails to start, re-runs `InitialCreate`, or loses its
  exceptions after upgrading.
- An unknown database provider, a failed migration or an unreachable database stops the site from starting or
  breaks image URLs.
- A fifth package appears, a package ID changes, or a consumer's package graph gains a dependency on a package that
  does not exist (e.g. `...Persistence.Sqlite`).
- The SQL Server tests are silently skipped in CI.

## Constraints

- **Shipped migration ID.** `20260630132738_InitialCreate` has shipped since 17.2.0 and is recorded in EF's default
  history table `__EFMigrationsHistory` on existing sites, on both SQLite and SQL Server. Both new provider projects
  must contain an `InitialCreate` with **exactly that migration ID** (the `[Migration("20260630132738_InitialCreate")]`
  attribute), and the history table stays the default. `dotnet ef migrations add` generates a new timestamp: the
  builder must keep the old ID (rename the generated files/attribute, or generate then adjust) and regenerate the
  model snapshot consistently.
- **Same schema.** The generated per-provider migrations must create the same columns the current migration does:
  SQL Server `uniqueidentifier`/`int`/`bit`, SQLite `TEXT`/`INTEGER`/`INTEGER`, primary key
  `PK_PageSpeedOptimizer_MediaExceptions`. Verify by comparing the generated `Up()` with the current one.
- **Four packages.** Today nothing in `src/code` sets `IsPackable=false`, so `Umbraco.Community.PagespeedOptimizer`,
  `.Core`, `.Infrastructure` and `.BackOffice` ship. `Persistence.Sqlite` and `Persistence.SqlServer` reference
  Infrastructure, so Infrastructure cannot contain them.
- StyleCop warnings-as-errors, XML docs on public and internal members, copyright header on every file (also on
  generated migrations, as the Tracker's `add-migration.ps1` does).

## Approaches considered

### Packaging of the two persistence projects

- **A. Bundle them into the main package** (`Umbraco.Community.PagespeedOptimizer`): `IsPackable=false`,
  `ProjectReference ... PrivateAssets="all"` from the main project, a pack target that adds only their DLLs and XML
  docs to `lib/net10.0`. Package count and IDs unchanged. Side effect: installing only `.Infrastructure` gives no
  database provider; media exceptions then switch off with a logged warning.
- **B. Ship them as two more packages.** Six packages; changes what consumers see.
- **C. The Tracker's single bundled package.** All projects bundled into one package.

**Chosen: A.** Dave decided to keep four packages; A is the only way to add the projects without a new package.

### SQL Server coverage of the integration tests

- **1. SQLite only.** Cheapest; the SQL Server migration never runs before a release.
- **2. Same persistence tests on both databases, SQL Server in CI** via a GitHub Actions `mssql` service container,
  locally skipped unless an environment variable is set. This is what the Tracker does
  (`Tracking/TrackingDatabaseFixture.cs`, `Tracking/SqlServerTestDatabase.cs`, `services: mssql` and the
  `PNFT_SQLSERVER_CONNECTION` / `PNFT_REQUIRE_SQLSERVER` variables in `pr-validation.yml`).
- **3. Testcontainers in the test code.** Every developer needs Docker. Dropped.

**Chosen: 2** (Dave's pick). It is the only option that tests the upgrade path on SQL Server, where most production
sites run.

### Migration history table

- Keep EF's default `__EFMigrationsHistory` (chosen), or move to an own table as the Tracker does
  (`MigrationsHistoryTable(...)`) and copy the existing row across on first start. Moving adds upgrade code and a
  failure mode for no user benefit. **Claude's call: keep the default.**

## Decided design

### 1. Projects and layout

```
src/
  Umbraco.Community.PagespeedOptimizer.slnx   folders /_BuildProps, /code, /test, /test-sites
  code/
    Umbraco.Community.PagespeedOptimizer/                        main package; bundles the two persistence DLLs
    Umbraco.Community.PagespeedOptimizer.Core/
    Umbraco.Community.PagespeedOptimizer.Infrastructure/         DbContext, repository, provider selection, migration service
    Umbraco.Community.PagespeedOptimizer.Persistence.Sqlite/     IsPackable=false
    Umbraco.Community.PagespeedOptimizer.Persistence.SqlServer/  IsPackable=false
    Umbraco.Community.PagespeedOptimizer.BackOffice/
    Umbraco.Community.PagespeedOptimizer.BackOffice.Client/
  test/
    Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests/
    Umbraco.Community.PagespeedOptimizer.BackOffice.Tests/
    Umbraco.Community.PagespeedOptimizer.Integration.Tests/      new
scripts/
  add-migration.ps1, check-pending-model-changes.ps1
.config/dotnet-tools.json                                        dotnet-ef, pinned
.github/scripts/check-package.ps1                                new
```

`test-sites/Website-V18` stays in the solution; make sure it never produces a package (set `IsPackable=false` if
`dotnet pack` on the solution produces one — the package check below will show it).

### 2. Provider abstraction

As the Tracker's `ITrackingDatabaseProvider` / `TrackingDatabaseProviderSelector`:

- An interface (name e.g. `IPageSpeedOptimizerDatabaseProvider`) with `ProviderName` (Umbraco's provider name:
  `Microsoft.Data.Sqlite`, `Microsoft.Data.SqlClient`) and `ConfigureDbContext(DbContextOptionsBuilder, string connectionString)`.
  Each implementation calls `UseSqlite` / `UseSqlServer` with `MigrationsAssembly(<its own assembly>)` and leaves the
  history table at the default.
- A selector in Infrastructure picks the registered provider whose name matches `ConnectionStrings.ProviderName`
  (case-insensitive).
- **Custom providers are not supported** (Dave's decision). The interface, the selector, the provider
  implementations, their composers and `PageSpeedOptimizerDbContext` are all `internal`; nothing in this design adds
  public API. Only SQLite and SQL Server (the databases Umbraco supports) are covered. Because the interface is
  internal it lives in Infrastructure, so `.Core` gains no EF Core dependency.
- `AddUmbracoDbContext<PageSpeedOptimizerDbContext>` configures options through the selector; with no match the
  options stay unconfigured. Replaces today's `optionsBuilder.UseDatabaseProvider(providerName, connectionString)`.
  Keep `shareUmbracoConnection` behaviour equivalent to today unless the Tracker's registration shows a reason not to
  (builder: compare and note the choice in the PR).
- Each provider project: a composer `[ComposeBefore(typeof(InfrastructureComposer))]` that registers its provider,
  a `DesignTimeDbContextFactory` for `dotnet ef`, and `Migrations/` with `InitialCreate` (old ID, see Constraints)
  and the model snapshot.
- `PageSpeedOptimizerDbContext` stays `internal` in Infrastructure, exposed to the two provider projects and the
  test projects with `InternalsVisibleTo`. If EF's generated code cannot work with an internal context, stop and
  raise it rather than making it public.
- The current `Infrastructure/Persistence/Migrations/` folder and `RunMediaExceptionsMigration` are removed.

### 3. Startup: migration service and persistence state

As the Tracker's `TrackingMigrationService` / `TrackingPersistenceState`:

- A `BackgroundService` waits until `IRuntimeState.Level == RuntimeLevel.Run`, selects the provider and runs
  `Database.MigrateAsync()` once.
- A persistence state (`Pending` → `Available` | `Unavailable`) with a "wait until ready" task.
- No matching provider: log (error if image optimization is enabled, otherwise warning) and set `Unavailable`.
  Migration failure: log the exception and set `Unavailable`. Neither stops the site.
- **The media exception cache is rebuilt after the migration succeeds**, not on `UmbracoApplicationStartedNotification`
  in parallel with it as today (today the two handlers race on a fresh install). `RebuildMediaExceptionCacheOnStartup`
  becomes "rebuild once persistence is `Available`"; when `Unavailable` the cache stays empty and
  `OptimizedImageUrlGenerator` uses the global `ImageOptimizationSettings`, as it already does for media without an
  exception. The refresher path (`MediaExceptionCacheRefresher`) is unchanged.
- **Management API while not `Available`** (Claude's call): `MediaExceptionManagementApiController` endpoints that
  touch the database return a problem response (503 with a clear title) instead of an unhandled exception.
  `GetDefaultValues` is unaffected. Whether the backoffice view shows that message nicely is left to the later
  client pieces; it must at least not crash.

### 4. Packaging

- The main project references both provider projects with `PrivateAssets="all"`, and a target hooked into
  `TargetsForTfmSpecificContentInPackage` (as the Tracker's `BundleReferencedProjectAssemblies`) adds **only the two
  persistence assemblies** and their XML docs to `lib/net10.0`. It must not bundle Core, Infrastructure or
  BackOffice, which stay package dependencies.
- The main package's dependency on `.Infrastructure` is pinned to the exact same version (`[x.y.z]`) (Claude's
  call). The bundled persistence DLLs are compiled against Infrastructure internals (the DbContext through
  `InternalsVisibleTo`, the composer they order against); a newer Infrastructure package next to an older main
  package could otherwise fail at composer scanning and stop the site. The four packages are always released
  together, so the pin costs consumers nothing. The package check asserts the exact range.
- The persistence projects need nothing beyond what Infrastructure already brings (`Umbraco.Cms.Persistence.EFCore`
  pulls in the EF SQLite and SQL Server providers); `Microsoft.EntityFrameworkCore.Design` stays `PrivateAssets=all`.
  If either project needs an extra runtime package, the main package must declare it.

### 5. Package content check

`.github/scripts/check-package.ps1` (modelled on the Tracker's, adapted to four packages) asserts:

- exactly four `.nupkg` files with the four expected IDs (symbol packages excluded);
- the main package contains `lib/net10.0/Umbraco.Community.PagespeedOptimizer.Persistence.Sqlite.dll` and
  `...Persistence.SqlServer.dll`, and its nuspec has no dependency whose ID contains `Persistence`;
- the main package depends on `.Infrastructure` (exact version range `[x.y.z]`) and `.BackOffice`;
- the BackOffice package contains the client bundle and `umbraco-package.json`, and the client bundle has no
  `localhost` (the Tracker checks this; it guards the OpenAPI `servers` problem described in `CLAUDE.md`).

### 6. Integration tests (`Umbraco.Community.PagespeedOptimizer.Integration.Tests`)

Project set up as the Tracker's (`Umbraco.Cms.Tests.Integration`, `NUnit` `VersionOverride="3.14.0"`, the deps.json
copy target, `appsettings.Tests.json` with `DatabaseType: SQLite`, references to both provider projects directly
because the main project's references are `PrivateAssets=all`). `Umbraco.Cms.Tests.Integration` gets a version in
`Directory.Packages.props` matching the test site's Umbraco 18 minor.

**Persistence tests, on both databases** (`[TestFixtureSource]` over SQLite and SQL Server, as the Tracker's
`TrackingDatabaseFixture`; SQL Server from `PSO_SQLSERVER_CONNECTION`, a server-level connection string; each
fixture creates and drops its own uniquely named database; `Assert.Ignore` when unset, `Assert.Fail` when
`PSO_REQUIRE_SQLSERVER=true`):

- A fresh database: `MigrateAsync` creates `PageSpeedOptimizer_MediaExceptions` with the expected columns and
  records `20260630132738_InitialCreate` in `__EFMigrationsHistory`.
- **Upgrade:** a database prepared the way the shipped migration left it (table created with the current column
  types, one existing row, history row `20260630132738_InitialCreate`): `MigrateAsync` succeeds, applies nothing,
  and the existing row is still there.
- Repository round trip: create, get by id, get by media key, get all, update, delete. These fixtures have no
  Umbraco runtime (as the Tracker's), so the repository runs through a thin test implementation of
  `IEFCoreScopeProvider<PageSpeedOptimizerDbContext>` over the fixture's DbContext (Claude's call). The real Umbraco
  scope path is proven by the SQLite boot tests below.
- Running the migration twice is harmless.

**Boot tests, on SQLite** (Umbraco's test server base, as the Tracker's `PackageBootTests`):

- Umbraco starts with the package composed; the migration service reaches `Available`; the cache is rebuilt after it.
- With no registered provider for the configured provider name (e.g. remove the provider registrations in the test's
  builder), the site still starts, the state is `Unavailable`, an error is logged, and image URLs fall back to the
  global settings.
- The management API returns the problem response while persistence is `Unavailable`.

A cheap unit test in `Infrastructure.Tests` asserts both provider assemblies contain a migration with ID
`20260630132738_InitialCreate`, so a regenerated migration with a new timestamp fails fast.

Existing tests touching the removed pieces (`PageSpeedOptimizerDbContextTests`, `InfrastructureComposerTests`)
are updated or moved, not deleted without replacement.

### 7. Workflows

`pr-validation.yml`:
- `services: mssql` (`mcr.microsoft.com/mssql/server:2022-latest`, health check) as the Tracker; test-only SA
  password literal, never a real one.
- Test step env: `PSO_SQLSERVER_CONNECTION`, `PSO_REQUIRE_SQLSERVER: 'true'`.
- New steps: `Check pending model changes` (`pwsh scripts/check-pending-model-changes.ps1`), `Pack` to a directory,
  `Check package content`.

`beta-release.yml` and `release.yml`: the same mssql service, test env, pending-model check and package check
before their existing pack/push steps. Publishing targets and secrets unchanged.

Action version bumps (`checkout@v3` → `v4`, etc.) are allowed but not required.

### 8. Docs in the repo

`CLAUDE.md`: new projects in the structure, the persistence/provider architecture note (replacing the current
migration-on-startup description), how to add a migration (`scripts/add-migration.ps1`), how to run the SQL Server
tests locally (`PSO_SQLSERVER_CONNECTION`), and the "keep `20260630132738_InitialCreate`" rule.

## Calls made by Claude (check these)

- Bundle the persistence DLLs into the main package (follows from "four packages").
- Keep the default EF history table rather than the Tracker's own table.
- Rebuild the media exception cache after a successful migration instead of on `UmbracoApplicationStartedNotification`.
- Management API answers 503 problem details while persistence is unavailable.
- Error-level log for a missing provider only when image optimization is enabled, warning otherwise (as the Tracker).
- Environment variable names `PSO_SQLSERVER_CONNECTION` / `PSO_REQUIRE_SQLSERVER`.
- Pin the main package's `.Infrastructure` dependency to the exact version.
- Persistence tests on both databases use a thin test scope provider; the real Umbraco scope is covered on SQLite only.
- One PR for the whole round (the tests are what make the persistence change safe, so they land together).

## Left to the builder

- Exact names of the provider interface, selector, state and service types.
- How the old migration ID is preserved mechanically.
- Exact test names and file split.
- Whether `.gitattributes` is needed.
- Branch name (feature branch off `develop`, per the repo's branch strategy).
