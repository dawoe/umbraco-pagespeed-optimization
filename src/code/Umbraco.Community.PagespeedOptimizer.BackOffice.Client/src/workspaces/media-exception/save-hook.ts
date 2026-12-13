import type { MediaExceptionEditor } from "./media-exception-editor";

/** The parts of Umbraco's media workspace context the save hook replaces or reads. */
export interface SaveHookHost {
  performCreateOrUpdate?: (...args: any[]) => Promise<unknown>;
  getHasUnpersistedChanges?: () => boolean;
  requestSubmit?: () => Promise<void>;
  /** Read AFTER the original performCreateOrUpdate returns: creating an item may change it. */
  getUnique(): string | null | undefined;
}

export interface SaveHookCallbacks {
  /** The override could not be saved (the media item itself was saved). The save still fails. */
  onSaveFailed(error: unknown): void;
  /** A submit resolved while the override was and still is dirty, without the save hook running. */
  onTripwire(): void;
}

type HookedMethod = "performCreateOrUpdate" | "getHasUnpersistedChanges" | "requestSubmit";

/**
 * Wrappers whose hook was uninstalled while a newer hook wrapped them. They now only pass through; a newer
 * hook restoring "its previous value" skips them and restores what they replaced.
 */
const retired = new WeakMap<object, { hadOwn: boolean; previous: unknown }>();

/**
 * Makes the host workspace's own save also save the override, includes the override in its
 * "unpersisted changes" check, and reports (tripwire) a submit that never reached the save hook.
 * The methods are replaced as own properties on the host; uninstall() puts the host back as it was. If a newer
 * hook has wrapped ours meanwhile, uninstall() leaves the newer wrappers in place and ours only pass through.
 */
export function installSaveHook(
  host: SaveHookHost,
  editor: Pick<MediaExceptionEditor, "isDirty" | "save">,
  callbacks: SaveHookCallbacks,
): { installed: boolean; uninstall(): void } {
  const originalPerform = host.performCreateOrUpdate;
  const originalHasChanges = host.getHasUnpersistedChanges;
  if (typeof originalPerform !== "function" || typeof originalHasChanges !== "function") {
    return { installed: false, uninstall: () => undefined };
  }
  const originalSubmit = host.requestSubmit;

  // False once uninstalled: from then on the wrappers only pass through (a newer hook may still call them).
  let active = true;

  const restorers: Array<() => void> = [];
  const replace = <K extends HookedMethod>(name: K, replacement: NonNullable<SaveHookHost[K]>): void => {
    const own = { hadOwn: Object.hasOwn(host, name), previous: host[name] as unknown };
    host[name] = replacement;
    restorers.push(() => {
      // Another (newer) hook replaced ours: leave its wrapper in place; ours is skipped when it restores.
      if (host[name] !== replacement) {
        retired.set(replacement, own);
        return;
      }
      let target = own;
      while (typeof target.previous === "function" && retired.has(target.previous)) {
        target = retired.get(target.previous)!;
      }
      if (target.hadOwn) {
        host[name] = target.previous as SaveHookHost[K];
      } else {
        delete host[name];
      }
    });
  };

  // One entry per requestSubmit call in flight; every one of them is marked when the save hook runs.
  const activeSubmits = new Set<{ hookRan: boolean }>();

  const perform = originalPerform.bind(host);
  replace("performCreateOrUpdate", async (...args: any[]) => {
    if (!active) return perform(...args);
    for (const submit of activeSubmits) submit.hookRan = true;
    const result = await perform(...args);
    if (editor.isDirty) {
      try {
        await editor.save(host.getUnique() ?? "");
      } catch (error) {
        callbacks.onSaveFailed(error);
        throw error;
      }
    }
    return result;
  });

  const hasChanges = originalHasChanges.bind(host);
  replace("getHasUnpersistedChanges", () => hasChanges() || (active && editor.isDirty));

  if (typeof originalSubmit === "function") {
    const submit = originalSubmit.bind(host);
    replace("requestSubmit", async () => {
      if (!active) return submit();
      const call = { hookRan: false };
      const dirtyAtStart = editor.isDirty;
      activeSubmits.add(call);
      let result: void;
      try {
        result = await submit();
      } finally {
        activeSubmits.delete(call);
      }
      if (dirtyAtStart && editor.isDirty && !call.hookRan) callbacks.onTripwire();
      return result;
    });
  }

  return {
    installed: true,
    uninstall: () => {
      if (!active) return;
      active = false;
      for (const restore of restorers.reverse()) restore();
    },
  };
}
