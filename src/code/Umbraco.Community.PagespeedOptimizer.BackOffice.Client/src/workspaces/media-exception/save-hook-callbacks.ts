import type { SaveHookCallbacks } from "./save-hook";

export const SAVE_FAILED_MESSAGE = "The image optimization settings were not saved.";
export const TRIPWIRE_MESSAGE =
  "The image optimization settings were not saved with the media item. Use the Save button on this tab.";

/** What the workspace context gives the save hook callbacks to act on. */
export interface SaveHookCallbackTarget {
  notifyError(message: string): void;
  enableFallbackSave(): void;
}

/**
 * Builds the save hook callbacks. Neither callback ever throws (they run inside Umbraco's save path).
 * The tripwire is one-shot: overlapping submits can fire it more than once, the user is told once.
 */
export function createSaveHookCallbacks(target: SaveHookCallbackTarget): SaveHookCallbacks {
  let tripped = false;

  return {
    onSaveFailed(error: unknown): void {
      try {
        console.error("[PagespeedOptimizer] Saving the media exception failed.", error);
        target.notifyError(SAVE_FAILED_MESSAGE);
      } catch {
        // Never let reporting break the save path.
      }
    },
    onTripwire(): void {
      if (tripped) return;
      tripped = true;
      try {
        target.enableFallbackSave();
      } catch {
        // Ignored: the notification below still tells the user.
      }
      try {
        console.warn("[PagespeedOptimizer] The media save did not save the image optimization settings.");
        target.notifyError(TRIPWIRE_MESSAGE);
      } catch {
        // Never let reporting break the save path.
      }
    },
  };
}
