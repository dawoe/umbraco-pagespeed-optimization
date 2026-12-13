# Umbraco 19 Support and v18 Maintenance Line Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Cut `v18/develop` + `v18/main` (betas as 18.1.1, stable releases from `v18/main`), then port the package to Umbraco 19 / .NET 11 as 19.0.0 on `feature/v19-support`.

**Architecture:** No product code changes. A probe showed the C# and TypeScript compile and pass unchanged on Umbraco 19. The work is branch and workflow plumbing, version and package bumps, lock files, test sites, CI and docs. The existing test suites are the regression net.

**Tech Stack:** .NET 11 SDK (11.0.101 is installed), Umbraco 19.0.0, EF Core 11.0.1, `@umbraco-cms/backoffice` 19.0.0, GitHub Actions, PowerShell.

**Spec:** `docs/superpowers/specs/2026-12-13-umbraco-19-support-design.md`

## Global Constraints

- v18 line: .NET 10, Umbraco `[18.1.1,19.0.0)`, version `18.1.1`. No other change.
- v19 line: `net11.0`, Umbraco `[19.0.0,20.0.0)`, `@umbraco-cms/backoffice` `^19.0.0`, version `19.0.0`.
- EF Core Design/InMemory `11.0.1`, `dotnet-ef` `11.0.1`, Moq `4.21.0`, Integration.Tests `Microsoft.NET.Test.Sdk` override `18.11.1`.
- Never change or re-ID `20260630132738_InitialCreate`. No new migrations.
- StyleCop and nullable warnings are errors. Every `packages.lock.json` and `package-lock.json` change is committed.
- `umbraco-package.json` `version` and its `?v=` cache-buster always equal the assembly version.
- **Outward actions are gated:** every `git push` and every PR needs Dave's explicit go-ahead at that moment. Pushing `v18/develop` publishes to MyGet.
- Stage files by explicit path, never `git add -A`. The spec and this plan are untracked until Task 4 commits them, and must not land on the v18 branches.

## Review Focus

1. **Existing v18 install upgraded to 19.** `InitialCreate` is already in `__EFMigrationsHistory` and rows exist. Expect no migration to re-run, rows kept, persistence `Available`. Covered by Task 5 (MigrationTests on both providers in CI) and Task 9 (manual upgrade of a V18 database).
2. **HMAC-signed image URLs on .NET 11 / ImageSharp 4.** URLs carrying the package's injected quality/format parameters must still validate (200, WebP served). Covered by Task 7, step 6.
3. **New media item that the server re-keys on create (19 changed `createScaffold`).** The override typed before the first save must be stored, not wiped by a reload. Covered by Task 9's manual save scenarios.
4. **Package consumed from the nupkg rather than project references.** The persistence DLLs must be under `lib/net11.0`, or sites get no database provider. Covered by Task 5 (`check-package.ps1` updated to net11.0).
5. **Site with no supported provider, or a failing migration, on .NET 11 hosting.** It must still boot with persistence `Unavailable`. Covered by Task 5 (`NoProviderBootTests`, `Failed_Migration_Sets_Unavailable_And_Logs_Error` must pass).

---

## Part 1: v18 maintenance line

### Task 1: Create `v18/develop` and `v18/main` with retargeted workflows

**Files:**
- Modify: `.github/workflows/beta-release.yml:8`, `.github/workflows/pr-validation.yml:6`, `.github/workflows/release.yml:21`

**Interfaces:**
- Produces: local branches `v18/develop` and `v18/main` pointing at the same commit ("Retarget workflows to v18 branches").

- [ ] **Step 1: Branch from `develop`.** `git switch develop`, then `git switch -c v18/develop`.
- [ ] **Step 2: Retarget the three workflows** (mirrors `origin/v17/develop`):
  - `beta-release.yml`: `branches: [ "develop" ]` → `branches: [ "v18/develop" ]`
  - `pr-validation.yml`: `    - develop` → `    - v18/develop`
  - `release.yml`: `if: github.ref == 'refs/heads/main'` → `if: github.ref == 'refs/heads/v18/main'`
- [ ] **Step 3: Verify.** Run `git diff --stat`. Expected: exactly 3 files, 1 line each. Run `git grep -n "v18/" -- .github/workflows`. Expected: the 3 new lines.
- [ ] **Step 4: Commit** the three workflow files: `git commit -m "Retarget workflows to the v18 branches"`.
- [ ] **Step 5: Create `v18/main` at this commit.** Run `git branch v18/main`, then `git rev-parse v18/main v18/develop`. Expected: the same SHA twice.

### Task 2: Bump `v18/develop` to 18.1.1

**Files:**
- Modify: `src/Directory.Build.props` (`AssemblyVersion`, `VersionPrefix`, `InformationalVersion`)
- Modify: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/public/umbraco-package.json` (`version`, `?v=`)

- [ ] **Step 1: Set** all three props to `18.1.1`, and in `umbraco-package.json` set `"version": "18.1.1"` and `entry-point.js?v=18.1.1`.
- [ ] **Step 2: Build and test as CI does.**
  - In the client folder: `npm ci; npm test; npm run build`
  - Then `dotnet restore src/`, `dotnet build -c Release --no-restore src/`, and `dotnet test -c Release --no-restore --no-build src/`
  - Expected: all green (SQL Server tests skipped locally).
- [ ] **Step 3: Pack and check.**
  - Run `dotnet pack -c Release --no-restore --no-build --output artifacts/nuget-v18 src/ --version-suffix beta-local`, then `pwsh .github/scripts/check-package.ps1 -PackageDirectory artifacts/nuget-v18`.
  - Expected: four `*.18.1.1-beta-local.nupkg`, and the check passes.
  - Delete `artifacts/nuget-v18` afterwards.
- [ ] **Step 4: Commit** the two files: `git commit -m "Bump v18 line to 18.1.1"`.

### Task 3: Publish the v18 branches (gated)

- [ ] **Step 1: Ask Dave** whether to push `v18/develop` and `v18/main` to origin, stating that the push of `v18/develop` publishes `18.1.1-beta-N` to MyGet. Stop until he says yes.
- [ ] **Step 2: Push.** `git push -u origin v18/main v18/develop`
- [ ] **Step 3: Check the beta run once it has finished.** Run `gh run list --branch v18/develop --workflow "Beta Release" --limit 1`. Expected: `completed success`. If it failed, use superpowers:systematic-debugging on the run log.

---

## Part 2: Umbraco 19 on `feature/v19-support`

### Task 4: Branch, commit docs, take `Website-V18` out of the solution

**Files:**
- Add: `docs/superpowers/specs/2026-12-13-umbraco-19-support-design.md`, `docs/superpowers/plans/2026-12-13-umbraco-19-support.md`
- Modify: `test-sites/Website-V18/Website-V18.csproj:23-25`
- Modify: `src/Umbraco.Community.PagespeedOptimizer.slnx` (remove the `/test-sites/` folder and its V18 entry; Task 7 re-adds the folder with V19)

**Interfaces:**
- Produces: branch `feature/v19-support`; a standalone `Website-V18` that builds against the published package.

- [ ] **Step 1: Branch.** `git switch develop`, then `git switch -c feature/v19-support`. Commit the spec and plan: `git commit -m "docs: Umbraco 19 support design and plan"`.
- [ ] **Step 2: Repoint V18.** Replace the three `ProjectReference`s (main package and both persistence projects) with `<PackageReference Include="Umbraco.Community.PagespeedOptimizer" Version="18.1.0" />`, placed in the same `ItemGroup`.
- [ ] **Step 3: Remove V18 from the solution.** Delete the `<Folder Name="/test-sites/">` block from the `.slnx`.
- [ ] **Step 4: Verify.**
  - Run `dotnet build test-sites/Website-V18/Website-V18.csproj`. Expected: success, restoring `Umbraco.Community.PagespeedOptimizer` 18.1.0 from nuget.org.
  - Run `dotnet restore src/; dotnet build -c Release --no-restore src/`. Expected: success, and the output no longer mentions Website-V18.
- [ ] **Step 5: Commit** the csproj and slnx: `git commit -m "Move Website-V18 out of the solution onto the published 18.1.0 package"`.

### Task 5: Move the server side to .NET 11 and Umbraco 19 (version 19.0.0)

**Files:**
- Modify: `src/Directory.Build.props` (`TargetFramework` → `net11.0`; the three version props → `19.0.0`)
- Modify: `src/Directory.Packages.props`:
  - the six Umbraco ranges → `[19.0.0,20.0.0)`
  - `Microsoft.EntityFrameworkCore.Design` and `.InMemory` → `11.0.1`
  - `Moq` → `4.21.0`
- Modify: `src/test/Umbraco.Community.PagespeedOptimizer.Integration.Tests/Umbraco.Community.PagespeedOptimizer.Integration.Tests.csproj:7-8` (override and its comment → `18.11.1`)
- Modify: `.config/dotnet-tools.json` (`dotnet-ef` → `11.0.1`)
- Modify: `src/code/Umbraco.Community.PagespeedOptimizer/Umbraco.Community.PagespeedOptimizer.csproj:9,20` (comments: `lib/net10.0` → `lib/$(TargetFramework)`, ".NET 10 SDK" → ".NET SDK (10 and 11)")
- Modify: `.github/scripts/check-package.ps1:78-80,89` (`lib/net10.0` → `lib/net11.0`)
- Modify: `.github/workflows/beta-release.yml:50,112`, `pr-validation.yml:44`, `release.yml:49,114` (`dotnet-version: '11.x'`)
- Modify: every `src/**/packages.lock.json` (regenerated)

- [ ] **Step 1: Apply all the edits above.**
- [ ] **Step 2: Regenerate the lock files.** Run `dotnet restore src/ --force-evaluate`. Expected: no NU1605/NU1107 errors. If restore demands another version bump, take the minimum version it names and note it in the commit message.
- [ ] **Step 3: Build.** Run `dotnet build -c Release --no-restore src/`. Expected: 0 errors.
- [ ] **Step 4: Test.** Run `dotnet test -c Release --no-restore --no-build src/`. Expected:
  - no failures
  - `NoProviderBootTests` (both tests) and `MediaExceptionMigrationServiceTests.Failed_Migration_Sets_Unavailable_And_Logs_Error` pass (Review Focus 5)
  - SQLite `MigrationTests.Upgrade_From_Shipped_Schema_Applies_Nothing_And_Keeps_Rows` passes (Review Focus 1)
  - If `PSO_SQLSERVER_CONNECTION` is set locally, run with it too.
- [ ] **Step 5: Model check.** Run `pwsh scripts/check-pending-model-changes.ps1`. Expected: `No pending model changes.`
- [ ] **Step 6: Pack and check** (Review Focus 4).
  - Run `dotnet pack -c Release --no-restore --no-build --output artifacts/nuget src/`, then `pwsh .github/scripts/check-package.ps1 -PackageDirectory artifacts/nuget`.
  - Expected: four `*.19.0.0.nupkg`, persistence DLLs under `lib/net11.0`, and the check passes.
  - Keep the NETSDK1085 workaround. Delete `artifacts/nuget` afterwards.
- [ ] **Step 7: Commit** the files listed above: `git commit -m "Target Umbraco 19 and .NET 11 (19.0.0)"`.

### Task 6: Move the backoffice client to `@umbraco-cms/backoffice` 19

**Files:**
- Modify: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/package.json` (`^18.1.1` → `^19.0.0`)
- Modify: `.../BackOffice.Client/package-lock.json` (regenerated)
- Modify: `.../BackOffice.Client/public/umbraco-package.json` (`"version": "19.0.0"`, `entry-point.js?v=19.0.0`)

- [ ] **Step 1: Bump and install.** Edit `package.json`, then run `npm install` in the client folder.
- [ ] **Step 2: Verify as CI does.** Run `npm ci; npm test; npm run build`. Expected: all 111 tests pass, and `tsc` and the vite build succeed.
- [ ] **Step 3: Re-check the save-hook members in the installed backoffice** (CLAUDE.md "Upgrading Umbraco"). Grep `node_modules/@umbraco-cms/backoffice` for `performCreateOrUpdate`, `getHasUnpersistedChanges` and `_handleSave` in the content-detail workspace base. Expected: all three present, and `_handleSave` calls `this.performCreateOrUpdate`.
- [ ] **Step 4: Rebuild .NET** so the static web assets pick up the new bundle: `dotnet build -c Release src/`. Expected: success.
- [ ] **Step 5: Commit** the three files: `git commit -m "Build the backoffice client against Umbraco 19"`.

### Task 7: Add the `Website-V19` test site

**Files:**
- Create: `test-sites/Website-V19/` (`Website-V19.csproj`, `Program.cs`, `appsettings.json`, `appsettings.Development.json`, `Properties/launchSettings.json`, `.gitignore`, `umbraco-package-schema.json`, plus the `Views/` and `wwwroot/` files the Clean package writes, tracked the same way V18 tracks them)
- Modify: `src/Umbraco.Community.PagespeedOptimizer.slnx` (re-add `<Folder Name="/test-sites/">` with `../test-sites/Website-V19/Website-V19.csproj`)
- Possibly modify: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/swagger.json` and `src/api/*` (only if regeneration changes more than the `servers` url)

- [ ] **Step 1: Scaffold.** Run `dotnet new install Umbraco.Templates::19.0.0`, then `dotnet new umbraco -n Website-V19 -o test-sites/Website-V19`. Flags are the builder's choice; use SQLite as the development database, like V18.
- [ ] **Step 2: Mirror V18.** In the csproj:
  - `net11.0`, `RootNamespace` `Website_V19`, the same MSBuild properties and ICU block as V18
  - `Umbraco.Cms` and `Umbraco.Cms.DevelopmentMode.Backoffice` `19.0.0`
  - `clean` `19.0.0-rc04`
  - `Microsoft.EntityFrameworkCore.Design` `11.0.1` with `PrivateAssets=all`
  - `ProjectReference`s to the main package and both persistence projects (same relative paths as V18 had)

  Copy `Program.cs`, `.gitignore`, the `Umbraco:Community:PageSpeedOptimizer` block and the `Umbraco:CMS` Unattended/Security settings from V18. Give it a new `Umbraco:CMS:Global:Id` GUID. Keep the template's generated `HMACSecretKey` unedited.

  In `launchSettings.json`, use `https://localhost:44372;http://localhost:43683`, so it can run next to V18.
- [ ] **Step 3: Add to the solution and build.** Run `dotnet restore src/; dotnet build -c Release --no-restore src/`. Expected: success, with Website-V19 built.
- [ ] **Step 4: Boot.** Run `dotnet run --project test-sites/Website-V19` in the background and let the unattended install finish. Expected: the backoffice login is served at `https://localhost:44372/umbraco`, and the log has no `PageSpeedOptimizer` errors. Persistence reaches `Available`: the `PageSpeedOptimizer_MediaExceptions` table exists in the SQLite database.
- [ ] **Step 5: OpenAPI.**
  - Run `curl -sk https://localhost:44372/umbraco/openapi/pagespeed-optimizer-management-api.json -o swagger.new.json` in the client folder.
  - Set its `servers[0].url` to `/` and diff it against `swagger.json`.
  - If the only differences are cosmetic (order, `servers`), delete `swagger.new.json` and keep the committed client.
  - Otherwise replace `swagger.json`, run `npm run generate-api` and `npm run build`, then repeat `npm test`. Expected: the same operations as today.
- [ ] **Step 6: Signed image URLs** (Review Focus 2).
  - Upload an image in the backoffice and render it on a Clean page.
  - In the page source, its URL carries `quality=70` and `format=webp` plus an `hmac=` parameter.
  - Request that URL. Expected: 200 with `Content-Type: image/webp`.
  - Then change one character of the `hmac` value. Expected: not 200, which proves signing is active.
- [ ] **Step 7: Stop the site and commit** `test-sites/Website-V19` (respecting its `.gitignore`), the `.slnx`, and the client files if Step 5 changed them: `git commit -m "Add Umbraco 19 test site"`.

### Task 8: Update the docs

**Files:**
- Modify: `README.md:3`
- Modify: `CLAUDE.md` (lines 7, 73-77, 106, 112, 120-122, 133, plus the Branch Strategy and Architecture Notes sections)

- [ ] **Step 1: README line 3** becomes: "This release targets Umbraco 19 (19.0.0+). Umbraco 18 is maintained on the `v18/*` branches (18.x releases). Umbraco 17 support ends at package version 17.2.1."
- [ ] **Step 2: CLAUDE.md:**
  - Overview: "v19.x, targeting .NET 11".
  - OpenAPI steps: boot `test-sites/Website-V19`, port 44372; the "gone in Umbraco 18" remark stays.
  - Packaging: `lib/net11.0`.
  - Test Sites:
    - V19 (Clean 19.0.0-rc04) is in the solution and references the persistence projects directly.
    - V18 is outside the solution on published 18.1.0, like V17 on 17.2.1. Adding either back breaks `dotnet restore src/`.
  - Load trigger and Upgrading Umbraco: "last verified on Umbraco 19.0.0". The 18.3 behaviour still holds in 19.0.0. Add the 19 note that `createScaffold` sets `isNew = true` before the scaffold request.
  - Branch Strategy: add "v18 maintenance: feature/hotfix → `v18/develop` (MyGet betas) → `v18/main` (NuGet release)".
  - Media exception persistence notes: new migrations scaffolded by EF Core 11 get class names like `_20261213120000_Name`. Suppress the naming rule in that migration file if StyleCop/CA flags it.
- [ ] **Step 3: Verify.** Run `git grep -n -e "net10" -e "Website-V18" -e "v18.x" -- CLAUDE.md README.md`. Expected: only intended references (V18 as the outside-the-solution site).
- [ ] **Step 4: Commit:** `git commit -m "docs: Umbraco 19 and the v18 maintenance line"`.

### Task 9: Manual verification, then push and PR (gated)

- [ ] **Step 1: Save scenarios** in `Website-V19`'s backoffice on an Image media item (Review Focus 3):
  - toggle the override and save: it persists after a reload
  - change the quality, then try to leave: the discard prompt appears
  - switch tabs: the values are kept
  - create a **new** image, set an override before the first save, then save: the override is stored, and a reload shows it
  - the preview shows both images with their sizes
- [ ] **Step 2: Upgrade path** (Review Focus 1). Stop both sites.
  - Copy `test-sites/Website-V18/umbraco/Data/Umbraco.sqlite.db` together with its `-wal` and `-shm` files (with at least one media exception override; create one in V18 first if there is none) over V19's database files. Back up V19's database first.
  - Copy V18's `wwwroot/media/` so the overridden image renders.
  - Boot V19 and let Umbraco's 18 → 19 upgrade run (with unattended upgrade on, or through the installer).
  - Expected: persistence `Available`; `select count(*) from __EFMigrationsHistory` is unchanged; the override still shows in the tab and still changes the front-end URL.
  - Restore V19's own database afterwards if it was replaced.
- [ ] **Step 3: Full automated pass once more:** Task 5 steps 3-6 and Task 6 step 2. Expected: all green.
- [ ] **Step 4: Ask Dave** whether to push `feature/v19-support` and open a PR into `develop`, and remind him not to merge before `v18/develop` is on origin. Stop until he says yes.
- [ ] **Step 5: Push and open the PR.**
  - Run `git push -u origin feature/v19-support`, then `gh pr create --base develop`.
  - Use a body summarising the version moves, the test-site swap, and the manual checks done (with results).
  - End the body with the attribution line.
- [ ] **Step 6: Bind the PR** with the ccd_pr tools and read its CI status. The design is done when `pr-validation.yml` (with SQL Server) is green. Merging is Dave's call.
