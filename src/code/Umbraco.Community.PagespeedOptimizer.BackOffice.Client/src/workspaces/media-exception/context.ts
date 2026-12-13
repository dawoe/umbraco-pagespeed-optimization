import { UmbContextBase } from "@umbraco-cms/backoffice/class-api";
import { UmbContextToken } from "@umbraco-cms/backoffice/context-api";
import type { UmbControllerHost } from "@umbraco-cms/backoffice/controller-api";
import type { Observable } from "@umbraco-cms/backoffice/external/rxjs";
import { UMB_NOTIFICATION_CONTEXT, type UmbNotificationContext } from "@umbraco-cms/backoffice/notification";
import { UmbBooleanState } from "@umbraco-cms/backoffice/observable-api";
import { createMediaExceptionApi } from "./api";
import { createLoadTrigger } from "./load-trigger";
import { MediaExceptionEditor } from "./media-exception-editor";
import { installSaveHook, type SaveHookHost } from "./save-hook";
import { createSaveHookCallbacks, SAVE_FAILED_MESSAGE } from "./save-hook-callbacks";

export const PAGESPEED_MEDIA_EXCEPTION_CONTEXT = new UmbContextToken<PagespeedMediaExceptionWorkspaceContext>(
  "PagespeedMediaExceptionWorkspaceContext",
);

/** The parts of Umbraco's media workspace context (this context's host) that are used here. */
type MediaWorkspaceHost = UmbControllerHost &
  SaveHookHost & {
    unique?: Observable<string | null | undefined>;
    isNew?: Observable<boolean | undefined>;
  };

/**
 * Lives next to the media workspace context of an Image (same conditions as the tab), so the override's
 * state survives tab switches and the media item's own Save / Ctrl+S also saves the override.
 */
export class PagespeedMediaExceptionWorkspaceContext extends UmbContextBase {
  readonly editor: MediaExceptionEditor;

  #host: MediaWorkspaceHost;
  #fallbackSave = new UmbBooleanState(false);
  #notifications?: UmbNotificationContext;
  #saveHook: { installed: boolean; uninstall(): void };

  /** True when the tab must show its own Save button: the save hook could not be installed or did not run. */
  readonly fallbackSave = this.#fallbackSave.asObservable();

  /** Umbraco constructs workspace contexts with the workspace context (here: media) as host. */
  constructor(host: UmbControllerHost) {
    super(host, PAGESPEED_MEDIA_EXCEPTION_CONTEXT);
    this.#host = host as MediaWorkspaceHost;
    this.editor = new MediaExceptionEditor(createMediaExceptionApi(this));

    this.consumeContext(UMB_NOTIFICATION_CONTEXT, (context) => {
      this.#notifications = context;
    });

    this.#saveHook = installSaveHook(
      this.#host,
      this.editor,
      createSaveHookCallbacks({
        notifyError: (message) => this.#notify("danger", message),
        enableFallbackSave: () => this.#fallbackSave.setValue(true),
      }),
    );
    if (!this.#saveHook.installed) {
      console.warn(
        "[PagespeedOptimizer] The media workspace has no performCreateOrUpdate/getHasUnpersistedChanges to hook into; " +
          "the image optimization settings get their own Save button.",
      );
      this.#fallbackSave.setValue(true);
    }

    const trigger = createLoadTrigger((unique, isNew) => {
      this.editor.load(unique, isNew).catch((error: unknown) => {
        console.error("[PagespeedOptimizer] Loading the media exception failed.", error);
      });
    });
    this.observe(this.#host.unique, (unique) => trigger.setUnique(unique), "pagespeedOptimizerObserveUnique");
    this.observe(this.#host.isNew, (isNew) => trigger.setIsNew(isNew), "pagespeedOptimizerObserveIsNew");
  }

  /** The media item's key (the workspace's unique), if known. */
  get mediaKey(): string | undefined {
    return this.#host.getUnique() ?? undefined;
  }

  getFallbackSave(): boolean {
    return this.#fallbackSave.getValue();
  }

  /** The tab's own Save (fallback mode only). Reports the outcome as a notification; never rejects. */
  async saveFromTab(): Promise<void> {
    try {
      await this.editor.save(this.mediaKey ?? "");
      this.#notify("positive", "Image optimization settings saved.");
    } catch (error) {
      console.error("[PagespeedOptimizer] Saving the media exception failed.", error);
      this.#notify("danger", SAVE_FAILED_MESSAGE);
    }
  }

  #notify(color: "positive" | "danger", message: string): void {
    this.#notifications?.peek(color, { data: { message } });
  }

  override destroy(): void {
    this.#saveHook?.uninstall();
    this.#fallbackSave.destroy();
    super.destroy();
  }
}

export default PagespeedMediaExceptionWorkspaceContext;
