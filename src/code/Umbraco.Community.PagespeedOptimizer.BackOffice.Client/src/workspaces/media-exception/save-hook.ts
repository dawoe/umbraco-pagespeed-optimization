import type { MediaExceptionEditor } from "./media-exception-editor";

/** The parts of Umbraco's media workspace context the save hook replaces or reads. */
export interface SaveHookHost {
  performCreateOrUpdate?: (...args: any[]) => Promise<unknown>;
  getHasUnpersistedChanges?: () => boolean;
  requestSubmit?: () => Promise<void>;
  /** Read AFTER the original performCreateOrUpdate returns: creating an item may change it. */
  getUnique(): string | undefined;
}

export interface SaveHookCallbacks {
  /** The override could not be saved (the media item itself was saved). The save still fails. */
  onSaveFailed(error: unknown): void;
  /** A submit resolved while the override was and still is dirty, without the save hook running. */
  onTripwire(): void;
}

type HookedMethod = "performCreateOrUpdate" | "getHasUnpersistedChanges" | "requestSubmit";

/**
 * Makes the host workspace's own save also save the override, includes the override in its
 * "unpersisted changes" check, and reports (tripwire) a submit that never reached the save hook.
 * The methods are replaced as own properties on the host; uninstall() puts the host back as it was.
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

  const restorers: Array<() => void> = [];
  const replace = <K extends HookedMethod>(name: K, replacement: NonNullable<SaveHookHost[K]>): void => {
    const hadOwn = Object.hasOwn(host, name);
    const previous = host[name];
    host[name] = replacement;
    restorers.push(() => {
      if (hadOwn) {
        host[name] = previous;
      } else {
        delete host[name];
      }
    });
  };

  // One entry per requestSubmit call in flight; every one of them is marked when the save hook runs.
  const activeSubmits = new Set<{ hookRan: boolean }>();

  const perform = originalPerform.bind(host);
  replace("performCreateOrUpdate", async (...args: any[]) => {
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
  replace("getHasUnpersistedChanges", () => hasChanges() || editor.isDirty);

  if (typeof originalSubmit === "function") {
    const submit = originalSubmit.bind(host);
    replace("requestSubmit", async () => {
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

  let installed = true;
  return {
    installed: true,
    uninstall: () => {
      if (!installed) return;
      installed = false;
      for (const restore of restorers.reverse()) restore();
    },
  };
}
