import {
  css,
  html,
  nothing,
  LitElement,
  customElement,
  state,
} from "@umbraco-cms/backoffice/external/lit";
import type { UUIToggleElement, UUISliderEvent } from "@umbraco-cms/backoffice/external/uui";
import { UmbElementMixin } from "@umbraco-cms/backoffice/element-api";
import { PAGESPEED_MEDIA_EXCEPTION_CONTEXT, type PagespeedMediaExceptionWorkspaceContext } from "./context";
import type { EditorStatus, OverrideValues } from "./media-exception-editor";
import "./preview.element";

/** The tab: reads and writes the workspace context's editor; the media item's own Save saves it. */
@customElement("media-exception-workspace-view")
export class MediaExceptionWorkspaceView extends UmbElementMixin(LitElement) {
  @state()
  private _status: EditorStatus = "loading";

  @state()
  private _values: OverrideValues = { override: false, quality: 85, forceWebp: false };

  @state()
  private _fallbackSave = false;

  @state()
  private _saving = false;

  @state()
  private _isNew = false;

  #context?: PagespeedMediaExceptionWorkspaceContext;
  #unsubscribe?: () => void;

  constructor() {
    super();

    this.consumeContext(PAGESPEED_MEDIA_EXCEPTION_CONTEXT, (context) => {
      this.#unsubscribe?.();
      this.#unsubscribe = undefined;
      this.#context = context;
      if (context) {
        this.#unsubscribe = context.editor.onChange(() => this.#readEditor());
        this.#readEditor();
      }
      this.observe(context?.fallbackSave, (fallbackSave) => {
        this._fallbackSave = fallbackSave === true;
      }, "pagespeedOptimizerObserveFallbackSave");
      this.observe(context?.isNew, (isNew) => {
        this._isNew = isNew === true;
      }, "pagespeedOptimizerObserveIsNew");
    });
  }

  override connectedCallback(): void {
    super.connectedCallback();
    if (this.#context && !this.#unsubscribe) {
      this.#unsubscribe = this.#context.editor.onChange(() => this.#readEditor());
      this.#readEditor();
    }
  }

  override disconnectedCallback(): void {
    super.disconnectedCallback();
    this.#unsubscribe?.();
    this.#unsubscribe = undefined;
  }

  #readEditor() {
    const editor = this.#context?.editor;
    if (!editor) return;
    this._status = editor.status;
    this._values = editor.values;
  }

  #onOverrideChange(e: Event) {
    this.#context?.editor.setValues({ override: (e.target as UUIToggleElement).checked });
  }

  #onQualityChange(e: UUISliderEvent) {
    this.#context?.editor.setValues({ quality: Number(e.target.value) });
  }

  #onForceWebpChange(e: Event) {
    this.#context?.editor.setValues({ forceWebp: (e.target as UUIToggleElement).checked });
  }

  async #onSave() {
    if (!this.#context) return;
    this._saving = true;
    try {
      await this.#context.saveFromTab();
    } finally {
      this._saving = false;
    }
  }

  static override styles = [
    css`
      :host {
        display: block;
        margin: var(--uui-size-layout-1);
        padding-bottom: var(--uui-size-layout-1);
      }

      .content {
        display: flex;
        flex-direction: column;
        gap: var(--uui-size-space-4);
        align-items: flex-start;
      }

      .fallback-save {
        display: flex;
        align-items: center;
        gap: var(--uui-size-space-3);
      }

      .hint {
        color: var(--uui-color-text-alt);
      }

      .unavailable {
        margin: 0;
        color: var(--uui-color-danger);
      }
    `,
  ];

  override render() {
    if (this._status === "loading") {
      return html`<uui-loader></uui-loader>`;
    }

    const disabled = this._status !== "ready";
    const values = this._values;

    return html`
      <uui-box>
        <div class="content">
          ${disabled
            ? html`<p class="unavailable">Image optimization overrides are unavailable right now.</p>`
            : nothing}

          <uui-toggle
            label="Override image optimizations"
            ?checked=${values.override}
            ?disabled=${disabled}
            @change=${this.#onOverrideChange}
          ></uui-toggle>

          ${values.override
            ? html`
                <uui-label>Quality: ${values.quality}</uui-label>
                <uui-slider
                  label="Quality"
                  min="1"
                  max="100"
                  step="1"
                  .value=${values.quality.toString()}
                  ?disabled=${disabled}
                  @change=${this.#onQualityChange}
                ></uui-slider>

                <uui-toggle
                  label="Force WebP"
                  ?checked=${values.forceWebp}
                  ?disabled=${disabled}
                  @change=${this.#onForceWebpChange}
                ></uui-toggle>
              `
            : nothing}

          ${this._fallbackSave
            ? html`
                <div class="fallback-save">
                  <uui-button
                    label="Save"
                    look="primary"
                    ?disabled=${disabled || this._saving || this._isNew}
                    @click=${this.#onSave}
                  ></uui-button>
                  ${this._isNew ? html`<span class="hint">Save the media item first.</span>` : nothing}
                </div>
              `
            : nothing}
        </div>
      </uui-box>

      ${values.override && this._status === "ready"
        ? html`
            <pagespeed-media-exception-preview
              .mediaKey=${this.#context?.mediaKey}
              ?isNew=${this._isNew}
              .quality=${values.quality}
              ?forceWebp=${values.forceWebp}
            ></pagespeed-media-exception-preview>
          `
        : nothing}
    `;
  }
}

export default MediaExceptionWorkspaceView;

declare global {
  interface HTMLElementTagNameMap {
    "media-exception-workspace-view": MediaExceptionWorkspaceView;
  }
}
