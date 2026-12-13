import { UmbContextBase } from "@umbraco-cms/backoffice/class-api";
import { UmbContextToken } from "@umbraco-cms/backoffice/context-api";
import type { UmbControllerHost } from "@umbraco-cms/backoffice/controller-api";
import { UMB_MEDIA_WORKSPACE_CONTEXT } from "@umbraco-cms/backoffice/media";
import { UMB_NOTIFICATION_CONTEXT, type UmbNotificationContext } from "@umbraco-cms/backoffice/notification";
import { UmbBooleanState } from "@umbraco-cms/backoffice/observable-api";
import { createMediaExceptionApi } from "./api";
import { createLoadTrigger } from "./load-trigger";
import { MediaExceptionEditor } from "./media-exception-editor";
import { installSaveHook } from "./save-hook";
import { createSaveHookCallbacks, SAVE_FAILED_MESSAGE } from "./save-hook-callbacks";
import { missingWorkspaceMembers } from "./workspace-guard";

export const PAGESPEED_MEDIA_EXCEPTION_CONTEXT = new UmbContextToken<PagespeedMediaExceptionWorkspaceContext>(
  "PagespeedMediaExceptionWorkspaceContext",
);

type MediaWorkspaceContext = typeof UMB_MEDIA_WORKSPACE_CONTEXT.TYPE;

const OBSERVE_UNIQUE = "pagespeedOptimizerObserveUnique";
const OBSERVE_IS_NEW = "pagespeedOptimizerObserveIsNew";

/**
 * Lives next to the media workspace context of an Image (same conditions as the tab), so the override's
 * state survives tab switches and the media item's own Save / Ctrl+S also saves the override.
 */
export class PagespeedMediaExceptionWorkspaceContext extends UmbContextBase {
  readonly editor: MediaExceptionEditor;

  #workspace?: MediaWorkspaceContext;
  #saveHook?: { installed: boolean; uninstall(): void };
  #fallbackSave = new UmbBooleanState(false);
  #isNew = new UmbBooleanState(undefined);
  #notifications?: UmbNotificationContext;
  #warnedHookMissing = false;
  #warnedMembersMissing = false;
  #callbacks = createSaveHookCallbacks({
    notifyError: (message) => this.#notify("danger", message),
    enableFallbackSave: () => this.#fallbackSave.setValue(true),
  });

  /** True when the tab must show its own Save button: the save hook could not be installed or did not run. */
  readonly fallbackSave = this.#fallbackSave.asObservable();

  /** Whether the media item is new (not yet saved); undefined until the media workspace says so. */
  readonly isNew = this.#isNew.asObservable();

  /**
   * Umbraco constructs workspace contexts with an extension initializer as host (its host element is the
   * workspace element), so the media workspace context is consumed rather than taken from the arguments.
   */
  constructor(host: UmbControllerHost) {
    super(host, PAGESPEED_MEDIA_EXCEPTION_CONTEXT);
    this.editor = new MediaExceptionEditor(createMediaExceptionApi(this));

    this.consumeContext(UMB_NOTIFICATION_CONTEXT, (context) => {
      this.#notifications = context;
    });

    this.consumeContext(UMB_MEDIA_WORKSPACE_CONTEXT, (workspace) => {
      this.#detach();
      if (workspace) this.#attach(workspace);
    });
  }

  #attach(workspace: MediaWorkspaceContext): void {
    const missing = missingWorkspaceMembers(workspace);
    if (missing.length > 0) {
      if (!this.#warnedMembersMissing) {
        this.#warnedMembersMissing = true;
        console.warn(
          `[PagespeedOptimizer] The media workspace context has no ${missing.join(", ")}; ` +
            "image optimization overrides are unavailable.",
        );
      }
      this.editor.markUnavailable();
      return;
    }

    this.#workspace = workspace;
    this.#saveHook = installSaveHook(workspace, this.editor, this.#callbacks);
    if (!this.#saveHook.installed) {
      if (!this.#warnedHookMissing) {
        this.#warnedHookMissing = true;
        console.warn(
          "[PagespeedOptimizer] The media workspace has no performCreateOrUpdate/getHasUnpersistedChanges to hook into; " +
            "the image optimization settings get their own Save button.",
        );
      }
      this.#fallbackSave.setValue(true);
    }

    const trigger = createLoadTrigger((unique, isNew) => {
      this.editor.load(unique, isNew).catch((error: unknown) => {
        console.error("[PagespeedOptimizer] Loading the media exception failed.", error);
      });
    });
    this.observe(workspace.unique, (unique) => trigger.setUnique(unique), OBSERVE_UNIQUE);
    this.observe(
      workspace.isNew,
      (isNew) => {
        this.#isNew.setValue(isNew);
        trigger.setIsNew(isNew);
      },
      OBSERVE_IS_NEW,
    );
  }

  /** Lets go of the current media workspace context: the host methods are restored, observers removed. */
  #detach(): void {
    this.#saveHook?.uninstall();
    this.#saveHook = undefined;
    this.#workspace = undefined;
    this.removeUmbControllerByAlias(OBSERVE_UNIQUE);
    this.removeUmbControllerByAlias(OBSERVE_IS_NEW);
  }

  /** The media item's key (the workspace's unique), if known. */
  get mediaKey(): string | undefined {
    return this.#workspace?.getUnique() ?? undefined;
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
    this.#detach();
    this.#fallbackSave.destroy();
    this.#isNew.destroy();
    super.destroy();
  }
}

export default PagespeedMediaExceptionWorkspaceContext;
