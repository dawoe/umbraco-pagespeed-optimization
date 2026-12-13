# Media Exception Preview and Save-with-Media Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Show "As served today" vs "With override" previews (with file sizes) on the media exception tab, and save the override through the media item's own Save button with the "discard changes?" warning.

**Architecture:** A new management API endpoint builds both preview URLs with Umbraco's `IImageUrlGenerator` (so URL signing applies). On the client, framework-free logic (`MediaExceptionEditor`, `installSaveHook`, small utils) is unit-tested with Vitest; a thin Umbraco `workspaceContext` adapter wires it to the media workspace by wrapping `performCreateOrUpdate`, `getHasUnpersistedChanges` and (tripwire) `requestSubmit`; the view only renders the context's state.

**Tech Stack:** .NET 10 / Umbraco 18 management API, NUnit + Moq; Lit + `@umbraco-cms/backoffice` ^18.1.1, `@hey-api/openapi-ts`, Vite, Vitest.

**Spec:** `docs/superpowers/specs/2026-12-13-media-exception-preview-and-save-design.md`

Branch: `feature/media-exception-preview-save` (cut from `feature/solution-restructure`, already created). Never push.

## Global Constraints

- The tab, its new workspace context, and nothing else, are gated by the same three conditions: `Umb.Workspace.Media`, content type alias `Image`, `pagespeedoptimizer.condition.imageOptimizationEnabled`.
- Preview shown only while "Override image optimizations" is on. Left label `As served today` = global `ImageOptimization.DefaultImageQuality` / `ForceWebP`, never the saved override. Right label `With override` = values on screen.
- File size under each preview image, from the same download that displays it (`blob.size`), formatted by `formatFileSize`.
- Preview width default `600`, capped at `2000`; images never upscaled.
- No Save button on the tab, except in fallback mode (guard or tripwire). Fallback reuses today's behaviour and its message `Image optimization settings saved.`
- Copy (exact): `As served today`, `With override`, `Save the image to see a preview.`, `Preview unavailable`, `The image optimization settings were not saved.`, `Image optimization overrides are unavailable right now.`, `The image optimization settings were not saved with the media item. Use the Save button on this tab.`
- C#: StyleCop with warnings as errors, XML docs on public and internal members, copyright header, `using` outside the namespace; no new build warnings vs the branch base.
- New C# public types only where the management API needs them (controller, response model); everything else internal.
- After the OpenAPI document is regenerated, strip its top-level `servers` block before committing (CLAUDE.md).
- Commit trailer: `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

1. Override-only change (media fields untouched) then Save → the override is stored (Umbraco always calls `performCreateOrUpdate`; pinned in Task 4's hook tests).
2. Brand-new image: override set before first save is created with the unique read *after* the original create returns (Task 3/4 tests).
3. Image already has a saved override with `ForceWebp=true`, global `ForceWebP=false` → the left URL must not be WebP (Task 1 test).
4. Non-raster or unsupported file (e.g. SVG) → endpoint answers 404, tab shows `Preview unavailable`, no broken image (Task 1 test, Task 6 test).
5. Fast slider changes → an older preview response never replaces a newer one (Task 6 test of `createLatestOnly`).

---

### Task 1: Preview endpoint

**Files:**
- Create: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice/Controllers/MediaExceptionPreviewManagementApiController.cs`
- Create: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice/Models/MediaExceptionPreviewResponseModel.cs`
- Test: `src/test/Umbraco.Community.PagespeedOptimizer.BackOffice.Tests/Controllers/MediaExceptionPreviewManagementApiControllerTests.cs`

**Interfaces:**
- Produces: `GET /umbraco/management/api/v1/pagespeed-optimizer/v1/media-exception/preview/{mediaKey:guid}?quality=&forceWebp=&width=` (same `BackOfficeRoute`, `Authorize(Policy = AuthorizationPolicies.SectionAccessMedia)`, `MapToApi(Constants.ApiName)`, `ApiExplorerSettings(GroupName = "Page Speed Optimizer")` as the existing controller) → 200 `MediaExceptionPreviewResponseModel { string ServedTodayUrl; string WithOverrideUrl; }`, 404 when the media item does not exist, has no file, or its extension is not in `IImageUrlGenerator.SupportedImageFileTypes`; 400 for `quality` outside 1–100 (`[Range(1, 100)]` on the query parameter).
- Action: `public IActionResult GetPreview(Guid mediaKey, [FromQuery, Range(1, 100)] int quality, [FromQuery] bool forceWebp, [FromQuery] int? width)`.
- Constructor: `(IMediaService mediaService, MediaUrlGeneratorCollection mediaUrlGenerators, IImageUrlGenerator imageUrlGenerator, IOptions<PageSpeedOptimizerSettings> settings)`. File path via `media.TryGetMediaPath(Constants.Conventions.Media.File, mediaUrlGenerators, out var path)` (Umbraco.Extensions).
- URL options for each side: `ImageUrl = path`, `Width = clamp(width ?? 600, 1, 2000)`, `ImageCropMode = ImageCropMode.Max`, `Quality = <side quality>`, `CacheBusterValue = media.UpdateDate.Ticks.ToString(CultureInfo.InvariantCulture)`, `FurtherOptions = "format=webp"` when that side forces WebP, else `$"format={extension}"` — always setting `format` keeps `OptimizedImageUrlGenerator` from applying the saved override (it only adds WebP when `FurtherOptions` has no `format`, and keeps an explicit `Quality`).
- Does not use `IMediaExceptionService`, so it never answers 503. Mark the action `[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]`.

- [ ] **Step 1: Write the failing tests** (mock `IMediaService`, an `IMedia` whose `Properties` hold an `umbracoFile` property, a stub `IMediaUrlGenerator` in `new MediaUrlGeneratorCollection(() => [stub])`, and an `IImageUrlGenerator` mock that records the `ImageUrlGenerationOptions` it receives and returns a recognizable string):
  - `GetPreview_Returns_ServedToday_With_Global_Settings_And_WithOverride_With_Query_Values` — global 85/no WebP, query 40/true: left options `Quality == 85`, `FurtherOptions == "format=jpg"`; right `Quality == 40`, `FurtherOptions == "format=webp"`; both `Width == 600`, `ImageCropMode == Max`; response fields are the mock's return values.
  - `GetPreview_ServedToday_Ignores_Global_WebP_Off_Even_When_Query_Forces_WebP` — global `ForceWebP=false`, query `forceWebp=true` → left `FurtherOptions == "format=jpg"`.
  - `GetPreview_ServedToday_Uses_WebP_When_Global_ForceWebP_Is_On` → left `"format=webp"`.
  - `GetPreview_Caps_Width_At_2000` (width 5000 → 2000) and `GetPreview_Uses_600_When_Width_Missing`.
  - `GetPreview_Returns_404_When_Media_Not_Found`, `GetPreview_Returns_404_When_Media_Has_No_File`, `GetPreview_Returns_404_When_File_Type_Not_Supported` (`.svg`, supported types `jpg,png`).
- [ ] **Step 2:** Run `dotnet test src/test/Umbraco.Community.PagespeedOptimizer.BackOffice.Tests/ --filter MediaExceptionPreviewManagementApiControllerTests` → FAIL (type missing).
- [ ] **Step 3:** Implement the model and controller as specified above.
- [ ] **Step 4:** Same command → PASS; then `dotnet build -c Release src/` → no new warnings vs base.
- [ ] **Step 5: Commit** `feat: management API endpoint for media exception preview URLs`

### Task 2: Regenerate the OpenAPI document and TypeScript client

**Files:**
- Modify: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/swagger.json`, `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/src/api/*.gen.ts`

**Interfaces:**
- Produces: generated SDK method for Task 1's endpoint (expected `PageSpeedOptimizer.getMediaExceptionPreviewByMediaKey({ path: { mediaKey }, query: { quality, forceWebp, width } })` — record the actual name in the commit message body; Tasks 5–6 use it) and the `MediaExceptionPreviewResponseModel` type. Also picks up the 503 responses from the restructure.

- [ ] **Step 1:** Build the client (`npm ci && npm run build` in the client folder), then run `test-sites/Website-V18` in the background (`dotnet run --project test-sites/Website-V18`), wait for `https://localhost:44371/umbraco/openapi/pagespeed-optimizer-management-api.json` to answer, save it to the client's `swagger.json`, stop only the process you started.
- [ ] **Step 2:** Remove the top-level `servers` block from `swagger.json`; run `npm run generate-api` then `npm run build`. Expected: build passes; `git diff --stat` shows only `swagger.json` and `src/api/*.gen.ts`; `grep -r "localhost" src/api swagger.json` finds nothing.
- [ ] **Step 3:** Remove the "503 response … not yet in the committed swagger.json" note from CLAUDE.md.
- [ ] **Step 4: Commit** `chore: regenerate the management API client`

### Task 3: Vitest and the media exception editor

**Files:**
- Modify: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/package.json` (devDependency `vitest` compatible with the installed Vite 8; script `"test": "vitest run"`)
- Create: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/src/workspaces/media-exception/media-exception-editor.ts`
- Test: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/src/workspaces/media-exception/media-exception-editor.test.ts`

**Interfaces (no `@umbraco-cms/*` imports in this file):**
```ts
export interface OverrideValues { override: boolean; quality: number; forceWebp: boolean; }
export interface StoredOverride { id: string; quality: number; forceWebp: boolean; }
export interface MediaExceptionApi {
  getDefaults(): Promise<{ quality: number; forceWebp: boolean }>;
  getByMediaKey(mediaKey: string): Promise<StoredOverride | undefined>;
  create(mediaKey: string, values: { quality: number; forceWebp: boolean }): Promise<StoredOverride>;
  update(id: string, values: { quality: number; forceWebp: boolean }): Promise<StoredOverride>;
  remove(id: string): Promise<void>;
}
export class MediaExceptionUnavailableError extends Error {} // api adapters throw this for HTTP 503
export type EditorStatus = 'loading' | 'ready' | 'unavailable';
export class MediaExceptionEditor {
  constructor(api: MediaExceptionApi);
  readonly status: EditorStatus; readonly values: OverrideValues; readonly defaults: { quality: number; forceWebp: boolean };
  readonly isDirty: boolean;
  onChange(listener: () => void): () => void;           // returns unsubscribe
  load(mediaKey: string | undefined, isNew: boolean): Promise<void>; // isNew or no key → defaults, nothing stored
  setValues(patch: Partial<OverrideValues>): void;
  save(mediaKey: string): Promise<void>;                // no-op when !isDirty; throws on failure, values kept
}
```
Turning the override on with no stored override resets quality/forceWebp to the defaults (today's view behaviour).

- [ ] **Step 1: Write the failing tests** (fake `MediaExceptionApi` recording calls):
  - `load_Existing_Override_Sets_Values_And_Is_Not_Dirty`; `load_Without_Override_Uses_Defaults`; `load_New_Item_Does_Not_Query_By_Key`; `load_Another_Media_Key_Resets_State`; `load_503_Sets_Status_Unavailable`.
  - `setValues_Makes_Dirty_And_Back_To_Loaded_Is_Clean`; `turning_On_Without_Stored_Override_Resets_To_Defaults`.
  - `save_Not_Dirty_Makes_No_Call`; `save_On_Without_Stored_Creates_With_Given_Key`; `save_On_With_Stored_Updates`; `save_Off_With_Stored_Removes`; `save_Off_Without_Stored_Makes_No_Call`; `save_Success_Makes_Clean`; `save_Failure_Throws_And_Keeps_Values_Dirty`.
  - `onChange_Notifies_On_Load_SetValues_And_Save`.
- [ ] **Step 2:** `npm install -D vitest` (pin a version range in package.json), `npm test` → FAIL (module missing).
- [ ] **Step 3:** Implement `media-exception-editor.ts`.
- [ ] **Step 4:** `npm test` → PASS; `npm run build` → PASS (tsc must not include test files in the bundle; exclude `*.test.ts` from the Vite entry graph — they are not imported).
- [ ] **Step 5: Commit** `feat: media exception editor state with tests`

### Task 4: Save hook

**Files:**
- Create: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/src/workspaces/media-exception/save-hook.ts`
- Test: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/src/workspaces/media-exception/save-hook.test.ts`

**Interfaces (no `@umbraco-cms/*` imports):**
```ts
export interface SaveHookHost {
  performCreateOrUpdate?: (...args: any[]) => Promise<unknown>;
  getHasUnpersistedChanges?: () => boolean;
  requestSubmit?: () => Promise<void>;
  getUnique(): string | undefined;   // read AFTER the original performCreateOrUpdate returns
}
export interface SaveHookCallbacks { onSaveFailed(error: unknown): void; onTripwire(): void; }
export function installSaveHook(host: SaveHookHost, editor: Pick<MediaExceptionEditor, 'isDirty' | 'save'>, callbacks: SaveHookCallbacks):
  { installed: boolean; uninstall(): void };
```
Behaviour: `installed=false` and nothing replaced when `performCreateOrUpdate` or `getHasUnpersistedChanges` is not a function. Otherwise replace them on the instance (bound originals kept): `performCreateOrUpdate(...args)` → `await original(...args)`, then if `editor.isDirty` `await editor.save(host.getUnique()!)`; on save error call `onSaveFailed(error)` and rethrow. `getHasUnpersistedChanges()` → `original() || editor.isDirty`. If `requestSubmit` is a function, wrap it: remember `editor.isDirty` at start and whether the wrapped `performCreateOrUpdate` ran during it; when it resolves, dirty-at-start and still dirty and not ran → `onTripwire()`. `uninstall()` restores all three originals.

- [ ] **Step 1: Write the failing tests** (plain object host with spy methods):
  - `missing_Methods_Install_Nothing` (each of the two missing) → `installed === false`, host untouched.
  - `save_Runs_Original_Then_Editor_Save_With_Unique_Read_After_Original` (original changes the unique from `new-key` to `server-key`; editor.save receives `server-key`).
  - `override_Only_Change_Is_Saved` (original resolves without touching anything; dirty editor → save called).
  - `not_Dirty_Does_Not_Call_Editor_Save`.
  - `original_Failure_Skips_Editor_Save_And_Rethrows`.
  - `editor_Save_Failure_Calls_OnSaveFailed_And_Rethrows`.
  - `unpersisted_Changes_Combines_Original_And_Editor` (4 combinations).
  - `tripwire_Fires_When_Submit_Resolves_Without_Hook_Running_While_Dirty`; `tripwire_Silent_When_Hook_Ran`; `tripwire_Silent_When_Submit_Rejects`; `tripwire_Silent_When_Not_Dirty`.
  - `uninstall_Restores_Originals`.
- [ ] **Step 2:** `npm test` → FAIL.
- [ ] **Step 3:** Implement `save-hook.ts`.
- [ ] **Step 4:** `npm test` → PASS; `npm run build` → PASS.
- [ ] **Step 5: Commit** `feat: hook the media exception save into the media workspace save`

### Task 5: Workspace context and view (controls)

**Files:**
- Create: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/src/workspaces/media-exception/context.ts`
- Create: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/src/workspaces/media-exception/api.ts` (adapter `createMediaExceptionApi(host): MediaExceptionApi` over the generated SDK using `tryExecute(host, …, { disableNotifications: true })`; HTTP 503 → `MediaExceptionUnavailableError`, other errors → `Error`)
- Modify: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/src/workspaces/media-exception/manifest.ts`, `.../element.ts`

**Interfaces:**
- Produces: `export const PAGESPEED_MEDIA_EXCEPTION_CONTEXT = new UmbContextToken<PagespeedMediaExceptionWorkspaceContext>('PagespeedMediaExceptionWorkspaceContext')`; context class (default export) extends `UmbContextBase`, constructed by Umbraco with the media workspace context as host; exposes `editor: MediaExceptionEditor`, `mediaKey: string | undefined`, `fallbackSave: boolean` (observable via `UmbBooleanState`), `saveFromTab(): Promise<void>` (fallback Save: `editor.save` + notification `Image optimization settings saved.`).
- Manifest adds `{ type: 'workspaceContext', alias: 'pagespeedoptimizer.workspaceContext.mediaException', name: 'PagespeedOptimizer Media Exception Workspace Context', api: () => import('./context.ts'), conditions: <the view's three conditions> }` — export the shared conditions array once and use it for both.
- Context wiring: consume `UMB_MEDIA_WORKSPACE_CONTEXT` (or use the host) — observe `unique` and `isNew` → `editor.load(unique, isNew)` when the unique changes; `installSaveHook(host, editor, { onSaveFailed → error notification 'The image optimization settings were not saved.', onTripwire → error notification 'The image optimization settings were not saved with the media item. Use the Save button on this tab.' and fallbackSave=true })`; when `installed === false`, `console.warn` once and fallbackSave=true; `uninstall()` in `destroy()`.
- View: consumes `PAGESPEED_MEDIA_EXCEPTION_CONTEXT`; renders toggle / slider (`change` on release) / WebP toggle bound to `editor.values` via `setValues`; no Save button unless `fallbackSave`; status `unavailable` → controls disabled and the text `Image optimization overrides are unavailable right now.`; leaves a slot/placeholder for Task 6's preview under the controls.

- [ ] **Step 1:** Implement `api.ts`, `context.ts`, manifest and view changes.
- [ ] **Step 2:** `npm test` (still PASS) and `npm run build` → PASS, no TS errors.
- [ ] **Step 3: Manual check on Website-V18** (backoffice, Image media item; use the built-in browser): (a) change only the override → media Save → reload page → value kept; (b) same with Ctrl+S; (c) override off → Save → override removed; (d) change override, click another tree item → "discard changes?" prompt appears; (e) new Image: set override, upload, Save → override stored (check via reopen); (f) tab switch Details ↔ Pagespeed keeps unsaved values. Record results in the task report.
- [ ] **Step 4: Commit** `feat: save media exception overrides with the media item`

### Task 6: Preview UI

**Files:**
- Create: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/src/workspaces/media-exception/preview-utils.ts`
- Test: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/src/workspaces/media-exception/preview-utils.test.ts`
- Create: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/src/workspaces/media-exception/preview.element.ts`
- Modify: `.../element.ts` (render `<pagespeed-media-exception-preview>` under the controls while `values.override`)

**Interfaces:**
- `export function formatFileSize(bytes: number): string` — base 1024; `< 1024` → `"512 B"`; `< 1024²` → whole KB `"184 KB"`; else one decimal MB `"1.2 MB"`.
- `export function createLatestOnly<T>(): (promise: Promise<T>) => Promise<{ value: T; latest: boolean }>` — marks results of superseded calls `latest: false`.
- `export async function loadImage(url: string, fetchFn = fetch): Promise<{ objectUrl: string; size: number }>` — `fetchFn(url, { credentials: 'same-origin' })`, non-OK → throws; `URL.createObjectURL(blob)`, `size = blob.size`.
- Preview element `pagespeed-media-exception-preview`: properties `mediaKey`, `isNew`, `quality`, `forceWebp`; requests preview URLs via the Task 2 SDK method (`width` omitted → server default), then loads both images; "As served today" reloads only when the media key changes, "With override" when quality/forceWebp change (already debounced by `change` events); revokes object URLs on replace and in `disconnectedCallback`; per-image loading (`uui-loader`) and error (`Preview unavailable`); `isNew` → text `Save the image to see a preview.`; 404 from the endpoint → both sides `Preview unavailable`. Layout: two `figure`s side by side, stacked below ~600 px container width (CSS container query), each `figcaption` = label + size.

- [ ] **Step 1: Write the failing tests:** `formatFileSize_Bytes`, `_Kilobytes_Rounded` (188416 → `"184 KB"`), `_Megabytes_One_Decimal` (1258291 → `"1.2 MB"`); `createLatestOnly_Marks_Superseded_Result` (first resolves after second → first `latest:false`, second `true`); `loadImage_Returns_Size_From_Blob`; `loadImage_Throws_On_Non_OK`.
- [ ] **Step 2:** `npm test` → FAIL.
- [ ] **Step 3:** Implement utils, then the element, then wire it into the view.
- [ ] **Step 4:** `npm test` → PASS; `npm run build` → PASS.
- [ ] **Step 5: Manual check on Website-V18:** override on → both images with sizes; slider release → right image and size change; WebP on → right size drops for a JPEG; override off → preview gone; SVG or new item → the specified texts; set `Umbraco:CMS:Imaging:HMACSecretKey` in the site's appsettings (Development only, revert afterwards) → previews still load. Record results.
- [ ] **Step 6: Commit** `feat: side-by-side preview with file sizes on the media exception tab`

### Task 7: CI, docs and final verification

**Files:**
- Modify: `.github/workflows/pr-validation.yml`, `beta-release.yml`, `release.yml` (step `npm test` in the client folder after `npm ci`, before `npm run build`)
- Modify: `CLAUDE.md` (Media Exception Workspace View paragraph: context + save hook + preview endpoint, no own Save button except fallback, the tripwire; "Releasing a new version"/upgrade note: on every Umbraco upgrade re-check that the media workspace still exposes `performCreateOrUpdate` and `getHasUnpersistedChanges` and that `_handleSave` calls `this.performCreateOrUpdate`; Common Commands: `npm test`)
- Modify: `src/code/Umbraco.Community.PagespeedOptimizer.BackOffice.Client/public/umbraco-package.json` only if the release process requires it now — it does not; leave versions alone.

- [ ] **Step 1:** Edit the three workflows and CLAUDE.md.
- [ ] **Step 2: Full verification:** `npm ci && npm test && npm run build` (client); `dotnet build -c Release src/` (no new warnings); `dotnet test -c Release --no-build src/` (all pass; SQL Server cases skipped without `PSO_SQLSERVER_CONNECTION`); `dotnet pack -c Release --no-restore --no-build --output artifacts/nuget src/` then `pwsh .github/scripts/check-package.ps1 -PackageDirectory artifacts/nuget` → passes.
- [ ] **Step 3: Commit** `ci: run client unit tests; docs: media exception save and preview`
