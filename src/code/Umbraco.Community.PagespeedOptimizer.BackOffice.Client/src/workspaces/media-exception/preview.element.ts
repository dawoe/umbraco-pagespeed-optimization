import {
  css,
  html,
  nothing,
  LitElement,
  customElement,
  property,
  state,
  type PropertyValues,
} from "@umbraco-cms/backoffice/external/lit";
import { UmbElementMixin } from "@umbraco-cms/backoffice/element-api";
import { tryExecute } from "@umbraco-cms/backoffice/resources";
import { PageSpeedOptimizer } from "../../api";
import type { ExecutedResult } from "./api-result";
import {
  createLatestOnly,
  formatFileSize,
  loadImage,
  readPreviewUrls,
  shouldReloadServedToday,
  type PreviewUrls,
} from "./preview-utils";

type SideName = "left" | "right";

/** One side of the comparison. A previous image stays visible (dimmed) while its replacement loads. */
interface Side {
  objectUrl?: string;
  size?: number;
  loading: boolean;
  error: boolean;
}

type LoadedImage = { objectUrl: string; size: number } | undefined;

const LOADING: Side = { loading: true, error: false };
const UNAVAILABLE: Side = { loading: false, error: true };

const LABELS: Record<SideName, string> = {
  left: "As served today",
  right: "With override",
};

/**
 * Side-by-side preview of an image as the site serves it today (global settings) and with the override values
 * on screen. Images are downloaded as blobs so the size shown is that of the displayed download.
 * "As served today" only reloads when its URL changes (in practice: another media item) or its last download
 * failed; "With override" reloads on every quality/WebP change, which the tab only sends on slider release and
 * toggle changes.
 */
@customElement("pagespeed-media-exception-preview")
export class MediaExceptionPreviewElement extends UmbElementMixin(LitElement) {
  @property({ attribute: false })
  mediaKey?: string;

  @property({ type: Boolean })
  isNew = false;

  @property({ type: Number })
  quality = 85;

  @property({ type: Boolean })
  forceWebp = false;

  @state()
  private _left: Side = LOADING;

  @state()
  private _right: Side = LOADING;

  #requestUrls = createLatestOnly<PreviewUrls | undefined>();
  #loaders: Record<SideName, ReturnType<typeof createLatestOnly<LoadedImage>>> = {
    left: createLatestOnly<LoadedImage>(),
    right: createLatestOnly<LoadedImage>(),
  };

  /** The image URL each side shows or is loading; a landing download for any other URL is discarded. */
  #urls: Record<SideName, string | undefined> = { left: undefined, right: undefined };

  /** The media key the current URLs were requested for; undefined while nothing is requested. */
  #requestedKey?: string;

  protected override willUpdate(changed: PropertyValues<this>): void {
    super.willUpdate(changed);
    if (changed.has("mediaKey") || changed.has("isNew") || changed.has("quality") || changed.has("forceWebp")) {
      this.#refresh();
    }
  }

  override connectedCallback(): void {
    super.connectedCallback();
    // Reattached after a disconnect (which dropped the images): load again.
    if (this.hasUpdated && this.#requestedKey === undefined) this.#refresh();
  }

  override disconnectedCallback(): void {
    super.disconnectedCallback();
    this.#reset();
  }

  #refresh(): void {
    const key = this.mediaKey;
    if (!key || this.isNew) {
      this.#reset();
      return;
    }

    if (key !== this.#requestedKey) {
      this.#reset();
      this.#requestedKey = key;
    } else {
      // A right image still downloading for the previous values is discarded when it lands.
      this.#urls.right = undefined;
      this._right = { ...this._right, loading: true, error: false };
    }

    void this.#requestPreview(key, this.quality, this.forceWebp);
  }

  /** Drops both images (revoking their object URLs) and invalidates every request in flight. */
  #reset(): void {
    this.#requestedKey = undefined;
    this.#urls = { left: undefined, right: undefined };
    this.#setSide("left", LOADING);
    this.#setSide("right", LOADING);
  }

  async #requestPreview(key: string, quality: number, forceWebp: boolean): Promise<void> {
    const { value: urls, latest } = await this.#requestUrls(this.#fetchUrls(key, quality, forceWebp));
    if (!latest || !this.isConnected || key !== this.#requestedKey) return;

    if (!urls) {
      // 404 (no supported image file) or any other failure.
      this.#urls = { left: undefined, right: undefined };
      this.#setSide("left", UNAVAILABLE);
      this.#setSide("right", UNAVAILABLE);
      return;
    }

    if (shouldReloadServedToday(this.#urls.left, this._left, urls.servedTodayUrl)) this.#load("left", urls.servedTodayUrl);
    this.#load("right", urls.withOverrideUrl);
  }

  /** Calls the preview endpoint; resolves with undefined instead of rejecting, so staleness stays checkable. */
  async #fetchUrls(mediaKey: string, quality: number, forceWebp: boolean): Promise<PreviewUrls | undefined> {
    try {
      const executed = await tryExecute(
        this,
        PageSpeedOptimizer.getMediaExceptionPreviewByMediaKey({
          path: { mediaKey },
          query: { quality, forceWebp },
          throwOnError: false,
        }),
        { disableNotifications: true },
      );
      return readPreviewUrls(executed as ExecutedResult<unknown>);
    } catch (error) {
      console.error("[PagespeedOptimizer] Loading the image preview failed.", error);
      return undefined;
    }
  }

  #load(side: SideName, url: string): void {
    this.#urls[side] = url;
    const current = side === "left" ? this._left : this._right;
    this.#setSide(side, { ...current, loading: true, error: false });

    const download: Promise<LoadedImage> = loadImage(url).catch((error: unknown) => {
      console.error("[PagespeedOptimizer] Loading a preview image failed.", error);
      return undefined;
    });

    void this.#loaders[side](download).then(({ value, latest }) => {
      if (!latest || !this.isConnected || this.#urls[side] !== url) {
        if (value) URL.revokeObjectURL(value.objectUrl);
        return;
      }
      this.#setSide(side, value ? { ...value, loading: false, error: false } : UNAVAILABLE);
    });
  }

  /** Replaces a side, revoking the object URL it no longer shows. */
  #setSide(side: SideName, next: Side): void {
    const previous = side === "left" ? this._left : this._right;
    if (previous.objectUrl && previous.objectUrl !== next.objectUrl) URL.revokeObjectURL(previous.objectUrl);
    if (side === "left") this._left = next;
    else this._right = next;
  }

  static override styles = [
    css`
      :host {
        display: block;
        container-type: inline-size;
        margin-top: var(--uui-size-layout-1);
      }

      .figures {
        display: grid;
        grid-template-columns: 1fr 1fr;
        gap: var(--uui-size-space-5);
        align-items: start;
      }

      @container (max-width: 600px) {
        .figures {
          grid-template-columns: 1fr;
        }
      }

      figure {
        margin: 0;
        display: flex;
        flex-direction: column;
        gap: var(--uui-size-space-2);
        min-width: 0;
      }

      .image {
        position: relative;
        display: flex;
        align-items: center;
        justify-content: center;
        min-height: 120px;
        border: 1px solid var(--uui-color-border);
        border-radius: var(--uui-border-radius);
        /* Light checkerboard so transparent areas stay visible. */
        background-color: #fff;
        background-image:
          linear-gradient(45deg, #eee 25%, transparent 25%),
          linear-gradient(-45deg, #eee 25%, transparent 25%),
          linear-gradient(45deg, transparent 75%, #eee 75%),
          linear-gradient(-45deg, transparent 75%, #eee 75%);
        background-size: 16px 16px;
        background-position: 0 0, 0 8px, 8px -8px, -8px 0;
        overflow: hidden;
      }

      img {
        display: block;
        max-width: 100%;
        height: auto;
      }

      img.loading {
        opacity: 0.5;
      }

      .image uui-loader {
        position: absolute;
      }

      .unavailable {
        color: var(--uui-color-text-alt);
      }

      figcaption {
        display: flex;
        justify-content: space-between;
        gap: var(--uui-size-space-3);
      }

      .label {
        font-weight: bold;
      }

      .size {
        color: var(--uui-color-text-alt);
      }

      .hint {
        margin: 0;
        color: var(--uui-color-text-alt);
      }
    `,
  ];

  #renderFigure(side: SideName, value: Side) {
    const label = LABELS[side];
    return html`
      <figure>
        <div class="image">
          ${value.error
            ? html`<span class="unavailable">Preview unavailable</span>`
            : html`
                ${value.objectUrl
                  ? html`<img class=${value.loading ? "loading" : ""} src=${value.objectUrl} alt=${label} />`
                  : nothing}
                ${value.loading ? html`<uui-loader></uui-loader>` : nothing}
              `}
        </div>
        <figcaption>
          <span class="label">${label}</span>
          ${!value.loading && !value.error && value.size !== undefined
            ? html`<span class="size">${formatFileSize(value.size)}</span>`
            : nothing}
        </figcaption>
      </figure>
    `;
  }

  override render() {
    return html`
      <uui-box headline="Preview">
        ${this.isNew
          ? html`<p class="hint">Save the image to see a preview.</p>`
          : html`
              <div class="figures">
                ${this.#renderFigure("left", this._left)} ${this.#renderFigure("right", this._right)}
              </div>
            `}
      </uui-box>
    `;
  }
}

export default MediaExceptionPreviewElement;

declare global {
  interface HTMLElementTagNameMap {
    "pagespeed-media-exception-preview": MediaExceptionPreviewElement;
  }
}
