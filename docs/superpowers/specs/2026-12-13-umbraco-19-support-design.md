# Umbraco 19 Support and v18 Maintenance Line — Design

**Date:** 2026-12-13
**Branches:** `v18/develop`, `v18/main` (new, long-lived); `feature/v19-support` (off `develop`)
**Status:** Approved

## Goal

Two things, in this order:

1. **Keep v18 alive.** Cut a v18 maintenance line from today's code (the released 18.1.0) so that
   Umbraco 18 users can keep getting beta builds and stable 18.x releases after `develop`/`main`
   move on.
2. **Move the package to Umbraco 19.** On a feature branch off `develop`, make the package
   Umbraco 19-only and release it as `19.0.0`. `develop`/`main` become the v19 line.

Umbraco 19.0.0 (released 2026-12-10) targets **.NET 11** and EF Core 11.0.1, so this is also a
target-framework move.

## Decisions

| Decision | Choice |
| --- | --- |
| v18 branches | `v18/develop` (betas) and `v18/main` (stable releases), following the earlier `v17/develop` pattern. |
| v18 version | `18.1.1` on `v18/develop`, so betas are `18.1.1-beta-N` and do not collide with the released 18.1.0. *(Claude's call; bump to 18.2.0 instead if v18 features are planned.)* |
| v19 scope | Straight port, Umbraco 19 only. No new features, no multi-targeting. Same as 18.0.0 dropping 17. |
| v19 version | `19.0.0`. Umbraco ranges `[19.0.0,20.0.0)`, client `@umbraco-cms/backoffice` `^19.0.0`. |
| Test sites | `Website-V18` leaves the solution and references the published `18.1.0` package (as `Website-V17` did with 17.2.1). A new `Website-V19` on Umbraco 19.0.0 + Clean `19.0.0-rc04` joins the solution. |

### Approaches considered

- **Straight port, 19-only (chosen).** A throwaway probe (develop switched to Umbraco 19.0.0 /
  .NET 11, nothing kept) compiled with **zero C# code changes**. All 110 .NET tests passed (SQL Server tests
  skipped locally), the pending-model-changes check found no changes under EF Core 11, and `tsc` plus
  all 111 vitest tests passed against `@umbraco-cms/backoffice` 19.0.0. The work is mechanical.
- **Multi-target net10.0 + net11.0 (one package for 18 and 19).** Rejected: it would make the v18
  branch pointless, and conditional Umbraco/EF ranges plus one client bundle for two backoffice majors
  is complexity with no payoff.
- **Test site option (b), upgrade `Website-V18` in place and rename.** Rejected by Dave in favour of
  keeping a ready v18 reference site on `develop`.

## Part 1 — v18 maintenance line

Today `develop` and `main` hold identical content (released 18.1.0, tag `18.1.0`).

1. Create `v18/develop` from `develop`.
2. Commit 1 on `v18/develop` — retarget the workflows (mirrors `v17/develop`):
   - `.github/workflows/beta-release.yml`: `on.push.branches: [ "v18/develop" ]`
   - `.github/workflows/pr-validation.yml`: `on.pull_request.branches: [ v18/develop ]`
   - `.github/workflows/release.yml`: `if: github.ref == 'refs/heads/v18/main'`
3. Create `v18/main` at commit 1. It holds 18.1.0 code with v18 workflows, so a manual release
   from it can only ever publish from the v18 line.
4. Commit 2 on `v18/develop` — bump to `18.1.1`:
   - `src/Directory.Build.props`: `AssemblyVersion`, `VersionPrefix`, `InformationalVersion`
   - `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/public/umbraco-package.json`:
     `version` and the `?v=` cache-buster on `entry-point.js`
5. Push both branches. **Pushing `v18/develop` triggers `beta-release.yml`, which publishes
   `18.1.1-beta-N` to MyGet.** That is intended, but the push needs Dave's go-ahead at the time.

Later flow on this line: feature/hotfix branches → PR into `v18/develop` (betas) → PR into
`v18/main` → manual "Nuget Release" run on `v18/main`. Release tags (e.g. `18.1.1`) are created the
same way as today.

`develop`'s workflows stay as they are (beta on `develop`, release guarded to `main`), so after the
v19 merge `develop` publishes `19.0.0-beta-N` to MyGet.

Nothing else changes on the v18 line: it stays on .NET 10, Umbraco `[18.1.1,19.0.0)`.

## Part 2 — Umbraco 19 on `feature/v19-support` (off `develop`)

### 2.1 Target framework and versions

- `src/Directory.Build.props`: `TargetFramework` `net10.0` → `net11.0`; `AssemblyVersion`,
  `VersionPrefix`, `InformationalVersion` → `19.0.0`.
- `src/Directory.Packages.props`:
  - The six Umbraco entries (`Web.Website`, `Core`, `Api.Management`, `Imaging.ImageSharp`,
    `Persistence.EFCore`, `Tests.Integration`) `[18.1.1,19.0.0)` → `[19.0.0,20.0.0)`.
  - `Microsoft.EntityFrameworkCore.Design` and `.InMemory` `10.0.6` → `11.0.1` (matches Umbraco 19's EF).
  - `Moq` `4.20.72` → `4.21.0` (Umbraco.Cms.Tests.Integration 19 requires it; NU1605 otherwise).
  - Other test/analyzer packages unchanged unless restore forces a bump.
- `src/test/Umbraco.Community.PagespeedOptimizer.Integration.Tests/*.csproj`: the
  `Microsoft.NET.Test.Sdk` `VersionOverride` `18.8.1` → `18.11.1` (required by Tests.Integration 19);
  update its comment.
- `.config/dotnet-tools.json`: `dotnet-ef` `10.0.10` → `11.0.1`.
- `src/code/Umbraco.Community.PagespeedOptimizer/Umbraco.Community.PagespeedOptimizer.csproj`: update
  the comments that say `lib/net10.0` and ".NET 10 SDK" (the logic already uses `$(TargetFramework)`).
  Re-check whether the `BuildProjectReferences=false` / NETSDK1085 workaround is still needed on the
  .NET 11 SDK; keep it unless pack demonstrably works without it.
- `.github/scripts/check-package.ps1`: the expected paths hard-code `lib/net10.0` → `lib/net11.0`
  (found while planning).
- Regenerate and commit every `packages.lock.json` (`RestorePackagesWithLockFile` is on).

### 2.2 Backoffice client

- `package.json`: `@umbraco-cms/backoffice` `^18.1.1` → `^19.0.0`; regenerate and commit
  `package-lock.json` (CI uses `npm ci`). Lit, TypeScript, vite, vitest, `@hey-api/openapi-ts 0.99.0`
  unchanged (Umbraco 19 uses the same majors).
- `public/umbraco-package.json`: `version` and `?v=` → `19.0.0`.
- Regenerate `swagger.json` and the generated client from a running `Website-V19` (per CLAUDE.md).
  ASP.NET Core 11 drops the trailing slash on the server URL; the CLAUDE.md step "replace the
  `servers` url with `/`" still applies. If the regenerated client is byte-identical apart from that,
  keep the committed one.
- Re-verify the save hook / load trigger per CLAUDE.md "Upgrading Umbraco". Source diff 18.3.3 →
  19.0.0 shows `performCreateOrUpdate`, `getHasUnpersistedChanges`, `_handleSave`, `requestSubmit` and
  the `#create` order (`setUnique` before `setIsNew(false)`) unchanged and `resetState()` still sets
  `isNew` to `undefined`. New in 19: `createScaffold` sets `isNew = true` before the scaffold request,
  and load/scaffold run `initHook`/`incomingDataHook`. Neither should affect the load trigger, but the
  manual save scenarios must be run.

### 2.3 Test sites

**`test-sites/Website-V18`** (leaves the solution):
- Remove from `src/Umbraco.Community.PagespeedOptimizer.slnx`.
- Replace its three `ProjectReference`s (main package + both persistence projects) with
  `<PackageReference Include="Umbraco.Community.PagespeedOptimizer" Version="18.1.0" />`.
- Otherwise unchanged (net10.0, Umbraco 18.1.1, Clean 8.0.1).

**`test-sites/Website-V19`** (new, in the solution):
- Scaffold with the Umbraco 19.0.0 template (`Umbraco.Templates` 19.0.0), mirroring `Website-V18`:
  `net11.0`, `RootNamespace` `Website_V19`, the same MSBuild properties, app-local ICU,
  `Microsoft.EntityFrameworkCore.Design` 11.0.1 (`PrivateAssets=all`),
  `Umbraco.Cms.DevelopmentMode.Backoffice` 19.0.0, Clean `19.0.0-rc04` (the only v19 Clean build;
  prerelease is acceptable because this site never ships), and `ProjectReference`s to the main package
  and both persistence projects.
- `Program.cs`, `appsettings.json` package block and `.gitignore` copied from `Website-V18`, with a new
  `Umbraco:CMS:Global:Id`. Keep the template's generated `HMACSecretKey` (signed image URLs).
  .NET 11 decodes Base64 strictly, so the key must be the template's canonical Base64 and not hand-edited.
- Use a different HTTPS port from V18 only if the template does not already pick one; update the
  CLAUDE.md OpenAPI regeneration instructions to the V19 site and its port.

### 2.4 CI

All three workflows on `develop`: `dotnet-version: '10.x'` → `'11.x'` (both jobs in `beta-release.yml`
and `release.yml`). Node 24.13.1 is unchanged (Umbraco 19 requires >= 24.13). The SQL Server 2022
service is unchanged. EF Core 11 defaults SQL Server to compatibility level 160, which matches
SQL Server 2022.

### 2.5 Docs

- `README.md` line 3: targets Umbraco 19 (19.0.0+); Umbraco 18 is maintained on the `v18/*` branches
  (18.x releases).
- `CLAUDE.md`: v18/.NET 10 → v19/.NET 11 throughout; the Test Sites section (V19 in the solution, V18
  and V17 outside it, pinned to published packages); the OpenAPI regeneration steps point at
  `Website-V19`; the "Upgrading Umbraco" section names 19.0.0 as the last verified version; the branch
  strategy gains the `v18/develop` → `v18/main` line.
- Note in CLAUDE.md (architecture notes, migration rules): new migrations scaffolded by EF Core 11 get
  class names like `_20261213120000_Name`, which may trip StyleCop/CA naming rules; suppress per
  migration file if so. Existing migrations are untouched. `20260630132738_InitialCreate` must never be
  changed.

## Risks to watch (not expected to need code changes)

- **.NET 11 `BackgroundService` failure now stops the host.** `MediaExceptionMigrationService` must keep
  catching its own failures (it already sets `Unavailable` and does not throw). A boot test without a
  provider already covers this; keep it green.
- **EF Core 11 `MigrateAsync` throws `MigrationsNotFound`** when the assembly has no migrations. Both
  provider assemblies have migrations, so this should not fire.
- **OpenAPI:** ASP.NET Core 11 keeps every `[ProducesResponseType]` for the same status code; the
  "never declare 401/403" rule and `ControllerOpenApiTests` still apply.
- **Known vulnerability warning** `Microsoft.Bcl.Cryptography` 10.0.2 (NU1903) comes in transitively
  through Umbraco, and is already present on v18. Out of scope.

## Verification

Automated (on `feature/v19-support`):

1. `dotnet restore src/`, `dotnet build -c Release --no-restore src/`,
   `dotnet test -c Release --no-restore --no-build src/` pass with no StyleCop/nullable warnings.
2. `pwsh scripts/check-pending-model-changes.ps1` reports no pending changes.
3. In the client folder: `npm ci`, `npm test`, `npm run build` pass.
4. `dotnet pack -c Release --no-restore --no-build --output artifacts/nuget src/` produces the four
   `19.0.0` packages, with the persistence DLLs under `lib/net11.0`; `pwsh .github/scripts/check-package.ps1
   -PackageDirectory artifacts/nuget` passes.
5. PR CI (`pr-validation.yml`, with SQL Server) is green.

Requires a running site (`Website-V19`):

6. Boots; `/umbraco/openapi/pagespeed-optimizer-management-api.json` is served with the same operations
   as today.

Manual (browser):

7. The CLAUDE.md save scenarios on an Image media item (override saved with the media item, discard
   prompt, new item re-key, tab switch), the preview, and front-end image URLs / cache headers /
   compression.
8. **Upgrade path from an existing v18 install.** At the database level, the existing
   `MigrationTests.Upgrade_From_Shipped_Schema_Applies_Nothing_And_Keeps_Rows` test already covers this
   (SQLite locally, SQL Server in CI). It passed under EF Core 11 in the probe. Manually: copy a local
   `Website-V18` SQLite database that has media exception rows into `Website-V19`, boot, let Umbraco run
   its 18 → 19 upgrade, and check that persistence reaches `Available`, `__EFMigrationsHistory` gains no
   new row, and the overrides still show and apply. *(Claude's call, from the builder check.)*

For the v18 line: after pushing `v18/develop`, the Beta Release run is green and `18.1.1-beta-N`
appears on MyGet. `Website-V18` builds against the published 18.1.0 package.

## Where the work ends

- **Part 1** ends with `v18/develop` and `v18/main` pushed (after Dave approves the push) and a green
  Beta Release run.
- **Part 2** ends with `feature/v19-support` pushed and a PR open into `develop` with CI green. Merging it
  is Dave's decision, because the merge makes `develop` v19-only and publishes `19.0.0-beta-N` to MyGet. It
  should only happen once `v18/develop` is on origin. *(Claude's call, from the builder check.)*

## Out of scope

- New features, public API, route, config or database schema changes.
- Releasing 19.0.0 to NuGet (that happens through the usual `develop` → `main` + manual release).
- Changes to `v17/develop`.
- Fixing the transitive `Microsoft.Bcl.Cryptography` warning.

## Left to the builder

- Exact template flags for scaffolding `Website-V19`, and whether any Umbraco 19 template output (e.g.
  new appsettings keys) should be kept.
- Whether the NETSDK1085 workaround is still needed on the .NET 11 SDK (keep it if unsure).
- Commit granularity within `feature/v19-support`.
