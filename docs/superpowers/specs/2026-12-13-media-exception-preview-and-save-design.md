# Media exception: side-by-side preview and saving with the media item

Date: 2026-12-13. Status: draft for approval.
Builds on `feature/solution-restructure` (per-database persistence, 503 while storage is unavailable).

## Intent

An editor who overrides the image optimization for one image (the "Pagespeed Optimizer" tab on Media items of type
Image) cannot see what the override does, and has to remember a separate Save button on that tab. This work:

1. shows the image as the site serves it today next to the image with the override's settings, with file sizes, so
   the editor can judge the quality/size trade-off before saving;
2. removes the tab's own Save button: the override is saved by the media item's own Save button (and Ctrl+S), like
   every other field on the item, including the "discard changes?" warning.

## Goals

- **Preview** (shown only while "Override image optimizations" is on):
  - Left, labelled "As served today": the image with the global `ImageOptimization` settings
    (`DefaultImageQuality`, `ForceWebP`) — also when the image already has a saved override, so the comparison is
    always "default vs this override".
  - Right, labelled "With override": the image with the quality and WebP values currently on screen, saved or not.
  - Under each image its file size (e.g. "184 KB"), read from the same download that displays the image — no extra
    request.
  - Both images use the same width and crop, scaled to fit the tab. The right image refreshes when the slider is
    released or the WebP toggle changes, not on every drag step.
- **Saving**:
  - The tab has no Save button. The media item's Save button and Ctrl+S save the override: on + values → create or
    update; off → delete an existing override (back to the global settings). Same API endpoints as today.
  - Override values survive switching between the item's tabs while it is open.
  - A new Image media item can get an override before its first save; it is stored right after the item is created.
  - Unsaved override changes make Umbraco's "discard changes?" prompt appear when navigating away (and the browser's
    leave-page prompt), like the item's own fields.
  - If saving the override fails, the media item is still saved (Umbraco saves it first); the save is reported as
    failed with an error notification saying the image optimization settings were not saved, and the values stay on
    screen so pressing Save again retries.

## Non-goals

- No preview while the override is off.
- No change to how image URLs are generated on the public site.
- No preview of a file that is uploaded but not yet saved: the preview uses the stored file.
- No new settings in `appsettings.json`.

## Anti-goals (a failure even if it works)

- An editor presses Save, sees "saved", and the override was silently not saved.
- The preview shows broken images on a site with ImageSharp URL signing (`Umbraco:CMS:Imaging:HMACSecretKey`) on.
- A future Umbraco version silently disables saving the override.

## Constraints

- Umbraco 18 backoffice (Lit, `@umbraco-cms/backoffice` ^18.1.1), management API conventions already used by
  `MediaExceptionManagementApiController` (`BackOfficeRoute("pagespeed-optimizer/v{version:apiVersion}/media-exception")`,
  503 ProblemDetails while storage is unavailable).
- The view stays gated by the same three conditions (`Umb.Workspace.Media`, content type `Image`,
  `pagespeedoptimizer.condition.imageOptimizationEnabled`).
- StyleCop/XML-doc rules for C#; the TypeScript client is generated from the OpenAPI document (see CLAUDE.md), so the
  regeneration also picks up the 503 responses from the restructure.

## Approaches considered

**Preview URLs.**
1. *Server endpoint (chosen).* The tab asks the server for the two preview URLs; the server builds them with Umbraco's
   image URL generator, so they are signed when signing is on and follow the same quality/WebP rules as the site.
   Cost: one endpoint and a client regeneration.
2. *Browser builds `?quality=…&format=webp` itself.* No server change, but broken images on signed sites and the
   rules duplicated in TypeScript. Rejected.

**Saving.**
1. *Hook into the media workspace's own save (chosen).* A workspace context, alive while the media item is open,
   holds the override state; it wraps the media workspace's `performCreateOrUpdate` (public on
   `UmbContentDetailWorkspaceContextBase`, Umbraco 18.3) to save the override right after the item is persisted, and
   wraps `getHasUnpersistedChanges` so the discard prompt includes the override. Save and Ctrl+S both go through
   `performCreateOrUpdate`; a failure fails the save. Cost: relies on two methods Umbraco does not document as
   extension points → guarded fallback (below).
2. *Supported "entity updated" event only.* Safer against Umbraco changes, but the save is already reported as
   successful before ours runs, new items need special handling, and the discard warning the user asked for needs the
   internal `getHasUnpersistedChanges` override anyway. Rejected.

## Design

### Server: preview endpoint

`GET .../media-exception/preview/{mediaKey:guid}?quality={1-100}&forceWebp={bool}&width={int}` (a new controller class
on the same route as the existing media exception controller), returning `{ servedTodayUrl, withOverrideUrl }` (names are the builder's).
- Looks up the media item's stored image file (as Umbraco's own media URL logic does); 404 when the media item does
  not exist or has no image file.
- Builds both URLs through Umbraco's `IImageUrlGenerator` with explicit width, quality and format, so URL signing and
  the site's image processor apply. "As served today" uses the global `ImageOptimization` settings; it must NOT pick up
  the media item's saved override (pass the values explicitly so `OptimizedImageUrlGenerator` leaves them alone, or use
  the undecorated generator — builder's choice, covered by a test).
- Validates `quality` (1–100) like the existing create/update models; `width` has a sensible default and an upper cap.
- Does not touch the media exception storage, so it works (and does not answer 503) while storage is unavailable.
- Responds with no-cache semantics; the image URLs themselves are normal ImageSharp URLs.

### Client: workspace context

A new `workspaceContext` extension with the same three conditions as the view, so it exists exactly when the tab can.
- State: loaded override (id, quality, forceWebp) and current values (override on/off, quality, forceWebp); defaults
  from `getMediaExceptionDefaultValues`. Loaded when the workspace's unique is known; for a new item, starts from the
  defaults with no stored override.
- Dirty = current differs from loaded. The context replaces the host workspace's `getHasUnpersistedChanges` with one
  that returns `original() || dirty`.
- Save: replaces the host's `performCreateOrUpdate` with one that awaits the original, then (only if dirty) creates,
  updates or deletes the override using the workspace's unique *after* the original returns (a create may change the
  unique). On success: loaded := current. On failure: show an error notification and rethrow so the save is reported
  as failed; current values are kept.
- Both originals are restored when the context is destroyed.
- **Guard:** if the host has no `performCreateOrUpdate` or `getHasUnpersistedChanges` function, the context does not
  hook in, logs a console warning, and the view shows its own Save button (today's behaviour). Silent non-saving is an
  anti-goal.
- **Tripwire** for the case the existence guard cannot see (a future Umbraco keeps `performCreateOrUpdate` public
  but stops calling it from the media save path): wrap the workspace's public `requestSubmit` (Save button and Ctrl+S
  both call it); when it resolves while the override was and still is dirty and the save wrapper did not run during it, show an error notification that the image optimization settings were not saved and switch the view to its own
  Save button for the rest of the session. Covered by a context test.
- Verified against Umbraco 18.1.1 and 18.3.0: the Save button and Ctrl+S both reach `performCreateOrUpdate` via
  `requestSubmit` → `_handleSubmit` → `_handleSave`, and both wrapped methods are called through `this`, so
  instance-level replacement takes effect. A new item already has a client-generated unique, so use `getIsNew()` to
  tell new from existing; the create→edit URL switch keeps the same workspace context. CLAUDE.md gets a note to
  re-check these two methods on every Umbraco upgrade.
- When the workspace's unique changes to a different media item, the context reloads and resets its state.
- A 503 from the API on load shows the tab's controls disabled with a message that image optimization overrides are
  unavailable right now; on save it fails the save like any other error.

### Client: view

- Reads and writes the context's state; no API calls of its own and no Save button (except the guard fallback).
- Preview section under the controls while override is on: two figures side by side (stacked on narrow widths), each
  with a label, the image and its file size. Images are fetched (`fetch` → blob → object URL, revoked on replace and on
  disconnect) so the size is `blob.size`; loading and error states per image ("Preview unavailable"). A new item
  without a stored file shows "Save the image to see a preview." instead of the images.
- The right image is re-requested on slider `change` (release) and WebP toggle; stale responses are ignored.

### Tests

- C#: controller tests for the preview endpoint (URLs for global vs override values, saved override not applied to
  the left URL, 404 for unknown media / no file, quality validation).
- Client: add Vitest (as in the OEmbed Picker repo) with tests for the context: dirty tracking, save order (original
  first, then create/update/delete, using the post-create unique), failure rethrows and keeps values, no API call when
  not dirty, guard fallback when the host lacks the methods, originals restored on destroy. Run `npm test` in CI before
  the client build.
- Manual check on `test-sites/Website-V18`: existing image, new image, discard prompt, Ctrl+S, failure (storage
  unavailable).

## Left to the builder

Endpoint/response names, preview width default and cap, exact copy of labels and messages (within the meaning
above), the layout breakpoint, and how the server resolves the stored file path.

## My calls (not discussed)

- Preview endpoint is a separate controller on the media exception route and needs no storage.
- Guarded fallback to the old Save button if Umbraco's methods disappear, plus a runtime tripwire if the media save
  stops calling them, plus a CLAUDE.md upgrade-check note.
- Vitest added to the client and run in CI.
- Preview of a new, not yet saved image is not supported.
- This work goes on a new branch cut from `feature/solution-restructure`.
