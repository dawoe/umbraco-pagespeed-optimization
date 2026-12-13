# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

This is a NuGet package for Umbraco CMS (v19.x, targeting .NET 11) that provides three page speed optimizations:

- **Static asset caching** — cache-control headers for browser caching
- **Image optimization** — quality/format conversion with WebP support
- **Response compression** — Gzip/Brotli via ASP.NET Core middleware

## Solution Structure

```
src/
├── code/
│   ├── Umbraco.Community.PagespeedOptimizer/          # Entry point, WebApplication extensions
│   ├── Umbraco.Community.PagespeedOptimizer.Core/     # Configuration POCOs
│   ├── Umbraco.Community.PagespeedOptimizer.Infrastructure/  # Composers, middleware, URL generators, DbContext, migration service
│   ├── Umbraco.Community.PagespeedOptimizer.Persistence.Sqlite/     # SQLite provider + EF migrations (IsPackable=false, bundled into the main package)
│   ├── Umbraco.Community.PagespeedOptimizer.Persistence.SqlServer/  # SQL Server provider + EF migrations (IsPackable=false, bundled into the main package)
│   └── Umbraco.Community.PagespeedOptimizer.BackOffice/      # Razor class library for back-office UI
├── test/
│   ├── Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests/
│   ├── Umbraco.Community.PagespeedOptimizer.BackOffice.Tests/
│   └── Umbraco.Community.PagespeedOptimizer.Integration.Tests/  # Persistence (SQLite + SQL Server) and boot tests
└── Directory.Packages.props   # Central package version management
scripts/                       # add-migration.ps1, check-pending-model-changes.ps1
.github/scripts/               # check-package.ps1
```

## Common Commands

```bash
# Restore
dotnet restore src/

# Build
dotnet build -c Release --no-restore src/

# Test with coverage
dotnet test -c Release --no-restore --no-build /p:CollectCoverage=true /p:CoverletOutputFormat=cobertura src/

# Client unit tests (vitest), in src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/
npm test

# Run a single test project
dotnet test src/test/Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests/

# Fail when the EF model has changes no migration covers (SQLite and SQL Server; restores dotnet-ef itself)
pwsh scripts/check-pending-model-changes.ps1

# Add an EF migration to BOTH provider projects (no running site or database needed)
pwsh scripts/add-migration.ps1 -Name <Name>

# Pack NuGet, then check the four packages (what CI does). The main csproj sets BuildProjectReferences=false under --no-build,
# because its bundling target would otherwise trigger a build and fail with NETSDK1085 on .NET SDK 10.
dotnet pack -c Release --no-restore --no-build --output artifacts/nuget src/
pwsh .github/scripts/check-package.ps1 -PackageDirectory artifacts/nuget
```

### SQL Server tests locally

The persistence integration tests also run against SQL Server. Set `PSO_SQLSERVER_CONNECTION` to a **server-level**
connection string (the tests create and drop their own databases), for example a LocalDB instance:
`Server=(localdb)\<instance>;Integrated Security=true;TrustServerCertificate=True`. When it is not set, those tests are
ignored. In CI `PSO_REQUIRE_SQLSERVER=true` makes a missing connection a failure instead.

### Regenerating the OpenAPI document / TypeScript client

The management API's OpenAPI document is served at `/umbraco/openapi/pagespeed-optimizer-management-api.json`
(the old `/umbraco/swagger/...` URL is gone in Umbraco 18). To regenerate the committed client:

1. Boot `test-sites/Website-V19` (it must actually be running — the document is generated at runtime).
2. `curl -sk https://localhost:44372/umbraco/openapi/pagespeed-optimizer-management-api.json -o swagger.json` into `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/`.
3. Replace the top-level `servers` url with `/` before committing (do not remove the block: the generator then falls back to `baseUrl: 'swagger.json'`) — it carries the dev machine's own `https://localhost:44372` into the generated `client.gen.ts` / `types.gen.ts` as a hard-coded `baseUrl` and would ship in the production bundle.
4. In `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/`, run `npm run generate-api` and rebuild with `npm run build`.

## Code Style

StyleCop.Analyzers is enforced with warnings-as-errors. Key rules from `src/stylecop.json`:

- `using` directives go **outside** the namespace (`usingDirectivesPlacement: outsideNamespace`; also enforced by `src/.editorconfig`'s `csharp_using_directive_placement = outside_namespace:warning`).
- XML documentation comments are required on **public and internal** members (`documentInternalElements: true`).
- All files must have a copyright header.
- Nullable reference types are enabled.

## Architecture Notes

- **`InfrastructureComposer`** is the Umbraco composer that wires up all three features via `IUmbracoBuilder` extensions in `UmbracoBuilderExtensions.cs`.
- **`WebApplicationExtensions`** exposes the `UsePageSpeedOptimizer()` extension called in `Program.cs` of the consuming site.
- **`StaticFileOptionsConfiguration`** configures cache headers on static files via `IPostConfigureOptions<StaticFileOptions>`.
- **`OptimizedImageUrlGenerator`** wraps Umbraco's `IImageUrlGenerator` to inject quality/format parameters (decorator pattern). Before falling back to global `ImageOptimizationSettings`, it consults `IMediaExceptionCache` for a per-media quality/WebP override; the cache is isolated-cache-backed and only ever rebuilt asynchronously (by `MediaExceptionMigrationService` after a successful migration, and on distributed-cache refresh via `MediaExceptionCacheRefresher`), never inline on the `GetImageUrl()` hot path.
- **Media exception persistence** (EF Core, `PageSpeedOptimizerDbContext`, table `PageSpeedOptimizer_MediaExceptions`). All of this is `internal` except `MediaExceptionStorageUnavailableException` (Core, public); there are no custom providers.
  - `IPageSpeedOptimizerDatabaseProvider` (Infrastructure) is implemented once per database in `.Persistence.Sqlite` / `.Persistence.SqlServer` (each with its own composer, design-time factory and `Migrations/`). `DatabaseProviderSelector` picks the provider whose `ProviderName` matches Umbraco's `ConnectionStrings.ProviderName` (`Microsoft.Data.Sqlite` / `Microsoft.Data.SqlClient`); with no match the DbContext options stay unconfigured.
  - `MediaExceptionMigrationService` is a `BackgroundService`: it waits for `RuntimeLevel.Run`, runs `Database.MigrateAsync()` once, then sets `PersistenceState` to `Available` (or `Unavailable` on no provider / migration failure; neither stops the site). `Pending` is the initial state.
  - `MediaExceptionCache.RebuildAsync` only stores an empty map unless persistence is `Available`; the migration service rebuilds the cache after a successful migration. While unavailable, `OptimizedImageUrlGenerator` falls back to the global `ImageOptimizationSettings`, and the media exception management API endpoints that touch the database answer 503 (`MediaExceptionStorageUnavailableException` mapped to a ProblemDetails response); `GetDefaultValues` is unaffected.
  - **Rule: the migration service must never constructor-inject anything that reaches the EF scope provider or the pooled DbContext factory.** Doing so freezes `DbContextOptions` before the connection string exists on a fresh install, so the migration can never run. The service resolves the DbContext factory and the cache lazily, and `MediaExceptionRepository` takes `Lazy<IEFCoreScopeProvider<PageSpeedOptimizerDbContext>>`. Keep new consumers on the startup path lazy in the same way.
  - **Never change or re-ID `20260630132738_InitialCreate`** (in either provider project): existing installs have it recorded in `__EFMigrationsHistory`. New schema changes get new migrations via `scripts/add-migration.ps1`; CI runs `check-pending-model-changes.ps1`. EF Core 11 names newly scaffolded migration classes after the full ID (for example `_20261213120000_Name`); if StyleCop or a CA naming rule flags that, suppress the rule in that migration file only.
- All features are independently toggled and configured via `appsettings.json` under the `Umbraco:Community:PageSpeedOptimizer` key.
- **`BackOffice` project** is a Razor class library (`Microsoft.NET.Sdk.Razor`) that will host back-office UI for managing the optimizer settings from within the Umbraco admin panel.
- **Media Exception Workspace View** — `pagespeedoptimizer.workspaceView.mediaException` (in `Umbraco.Community.PagespeedOptimizer.BackOffice.Client/src/workspaces/media-exception/`) shows an "Override image optimizations" toggle, quality slider, and Force WebP toggle on Media items of type "Image", backed by `MediaExceptionManagementApiController`. It is gated by three workspace conditions: `Umb.Workspace.Media`, the built-in `Umb.Condition.WorkspaceContentTypeAlias` (matching `Image`), and a custom `pagespeedoptimizer.condition.imageOptimizationEnabled` condition (in `src/conditions/image-optimization-enabled/`) that calls the `GetDefaultValues` endpoint to check `ImageOptimizationSettings.Enabled`.
  - **Save hook.** A `workspaceContext` extension (`PAGESPEED_MEDIA_EXCEPTION_CONTEXT`, same three conditions as the view) consumes `UMB_MEDIA_WORKSPACE_CONTEXT` and holds the override state (`MediaExceptionEditor`), so values survive tab switches. `installSaveHook` (`save-hook.ts`) replaces `performCreateOrUpdate` on the media workspace instance (our save runs right after the media item saves; a failure fails the save) and `getHasUnpersistedChanges` (so Umbraco's discard prompt includes the override). Neither is an official extension point.
  - **Fallback.** If `performCreateOrUpdate` / `getHasUnpersistedChanges` are missing, the tab gets its own Save button and only a console warning is logged (no message to the editor). If the tripwire (wrapping `requestSubmit`) sees a save that skipped our hook, the tab gets its own Save button and the editor is shown an error notification telling them to use it. If `unique` / `isNew` / `getUnique` are missing, the tab shows "Image optimization overrides are unavailable right now." with no Save button (plus a console warning). The fallback Save is disabled for a new item ("Save the media item first.").
  - **Load trigger.** `load-trigger.ts` reloads the editor when the workspace's `unique` changes, except for a re-key during create: Umbraco's `#create` (18.3 and 19.0) calls `setUnique(serverKey)` while `isNew` is still true when the server assigned another key, and reloading then would wipe the override about to be saved. A real `load()` / `createScaffold()` always passes `isNew` through `undefined` (`resetState()`), which is what tells the two apart.
  - **Preview.** `preview.element.ts` calls `GET /media-exception/preview/{mediaKey}` (`MediaExceptionPreviewManagementApiController`), which builds both URLs server-side with `IImageUrlGenerator` so HMAC-signed URLs work. It never upscales. The client shows both images with their sizes, taken from the downloaded blob.
  - **Media access.** Both controllers require the Media section, and every endpoint that touches a media item also checks access to that item (`AuthorizeResourceAsync` with `MediaPermissionResource.WithKeys(mediaKey)` and `AuthorizationPolicies.MediaPermissionByResource`, as Umbraco's own media endpoints do), answering 403 when denied. Never add `[ProducesResponseType]` for 401 or 403: Umbraco's `BackOfficeSecurityRequirementsTransformer` adds both itself, and a duplicate breaks OpenAPI document generation (`ControllerOpenApiTests` guards this).

## Packaging

The main package `Umbraco.Community.PagespeedOptimizer` bundles the two persistence assemblies (dll + xml docs, into `lib/net11.0`; they are never published as their own packages) and pins `.Infrastructure` to the exact same version (`[x.y.z]`). `.github/scripts/check-package.ps1` verifies the four packages (main, Core, Infrastructure, BackOffice): bundled persistence DLLs present, pinned dependency, compiled client assets, and no dependency on a non-existent `Persistence.*` package.

## Integration tests

`Umbraco.Community.PagespeedOptimizer.Integration.Tests` has persistence tests (SQLite always, SQL Server via `PSO_SQLSERVER_CONNECTION`) and boot tests that start the package in a test server with and without a database provider. Boot tests must derive from `UmbracoTestServerTestBase` so that composers actually run.

## Test Sites

`test-sites/Website-V19/` is a full Umbraco v19 site (Clean `19.0.0-rc04` starter kit — no stable v19 Clean exists yet) used for manual testing, at `https://localhost:44372`. It is in the solution but is not packed or published. It references the two persistence projects directly (the local main package only bundles them at pack time).

`test-sites/Website-V18/` (Umbraco 18, published package 18.1.0) and `test-sites/Website-V17/` (Umbraco 17, published package 17.2.1) are the previous sites. They are deliberately **outside** the solution and reference the published `Umbraco.Community.PagespeedOptimizer` NuGet package rather than the local sources, which now target Umbraco 19. Keep it that way — adding either back to the solution will break `dotnet restore src/`.

## Releasing a new version

`src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/public/umbraco-package.json` carries its own
`version` field and a `?v=` cache-buster on the `entry-point.js` reference. It is copied into the nupkg as a
static web asset and is **not** driven by MSBuild versioning, so it must be bumped by hand on every release,
alongside `AssemblyVersion` / `VersionPrefix` / `InformationalVersion` in `src/Directory.Build.props`.

## Upgrading Umbraco

The media exception save hook relies on members of the media workspace that are not official extension points. On every Umbraco upgrade, re-check that the media workspace still exposes `performCreateOrUpdate` and `getHasUnpersistedChanges` and that `_handleSave` calls `this.performCreateOrUpdate` (in Umbraco 18.3: `content-detail-workspace-base.ts`), then run the manual save scenarios. Also re-check the load trigger (`load-trigger.ts`) against `#create` (18.3 can re-key via `setUnique(persisted.unique)` while `isNew` is still true, before `setIsNew(false)`) and against `resetState()` (18.3 sets `isNew` to `undefined` at the start of every `load()` / `createScaffold()`): if either changes, a re-key could reload the editor mid-save or a real load could be mistaken for a re-key.

Last verified against Umbraco 19.0.0, where all of the above still holds. New in 19: `createScaffold` sets `isNew = true` before the scaffold request (after `resetState()`), and load/scaffold run the new `initHook` / `incomingDataHook` hooks.

## Branch Strategy

Feature branches → `develop` → `main` (triggers NuGet release via GitHub Actions). Pushes to `develop` publish beta packages to MyGet.

Umbraco 18 is maintained on its own line: feature/hotfix branches → `v18/develop` (MyGet betas) → `v18/main` (manual NuGet release, guarded to `refs/heads/v18/main`). That line stays on .NET 10 and Umbraco `[18.1.1,19.0.0)`.

## Claude Code local setup

`.claude/settings.local.json` is gitignored and must be created manually by each developer. It grants Claude Code read/write access to the local source repositories for TrueLime packages and Umbraco itself, so Claude can browse their source code directly instead of relying on decompiled DLLs or web searches.

Create `.claude/settings.local.json` in the repo root with the paths that match where you have cloned these repositories locally:

```json
{
  "permissions": {
    "additionalDirectories": [
      "C:\\forks\\Umbraco-CMS-release-17.4.2\\Umbraco-CMS-release-17.4.2",      
    ]
  }
}
```

Adjust paths to match where you have cloned these repos. The file is already in `.gitignore`.
