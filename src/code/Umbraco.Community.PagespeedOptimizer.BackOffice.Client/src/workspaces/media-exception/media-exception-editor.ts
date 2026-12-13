export interface OverrideValues {
  override: boolean;
  quality: number;
  forceWebp: boolean;
}

export interface StoredOverride {
  id: string;
  quality: number;
  forceWebp: boolean;
}

export interface MediaExceptionApi {
  getDefaults(): Promise<{ quality: number; forceWebp: boolean }>;
  getByMediaKey(mediaKey: string): Promise<StoredOverride | undefined>;
  create(mediaKey: string, values: { quality: number; forceWebp: boolean }): Promise<StoredOverride>;
  update(id: string, values: { quality: number; forceWebp: boolean }): Promise<StoredOverride>;
  remove(id: string): Promise<void>;
}

/** Thrown by API adapters when the server answers HTTP 503 (storage unavailable). */
export class MediaExceptionUnavailableError extends Error {}

export type EditorStatus = "loading" | "ready" | "unavailable";

/** Framework-free state holder for a media item's image optimization override. */
export class MediaExceptionEditor {
  #api: MediaExceptionApi;
  #status: EditorStatus = "loading";
  #defaults = { quality: 85, forceWebp: false };
  #values: OverrideValues = { override: false, quality: 85, forceWebp: false };
  #loaded: OverrideValues = { override: false, quality: 85, forceWebp: false };
  #storedId: string | undefined;
  #listeners = new Set<() => void>();
  #loadToken = 0;
  #queue: Promise<void> = Promise.resolve();

  constructor(api: MediaExceptionApi) {
    this.#api = api;
  }

  get status(): EditorStatus {
    return this.#status;
  }

  get values(): OverrideValues {
    return { ...this.#values };
  }

  get defaults(): { quality: number; forceWebp: boolean } {
    return { ...this.#defaults };
  }

  /**
   * Dirty means the current values differ from the loaded state. When the override is off in both,
   * quality/forceWebp are irrelevant (they are not stored), so off versus off is always clean.
   * Only a 'ready' editor can be dirty: while loading or unavailable the values belong to no item on screen
   * (and could not be saved anyway).
   */
  get isDirty(): boolean {
    if (this.#status !== "ready") return false;
    const a = this.#values;
    const b = this.#loaded;
    if (a.override !== b.override) return true;
    if (!a.override) return false;
    return a.quality !== b.quality || a.forceWebp !== b.forceWebp;
  }

  onChange(listener: () => void): () => void {
    this.#listeners.add(listener);
    return () => {
      this.#listeners.delete(listener);
    };
  }

  async load(mediaKey: string | undefined, isNew: boolean): Promise<void> {
    const token = ++this.#loadToken;
    this.#status = "loading";
    this.#notify();

    try {
      const lookup = isNew || !mediaKey;
      const [defaults, stored] = await Promise.all([
        this.#api.getDefaults(),
        lookup ? Promise.resolve(undefined) : this.#api.getByMediaKey(mediaKey),
      ]);
      if (token !== this.#loadToken) return;

      this.#defaults = { ...defaults };
      this.#storedId = stored?.id;
      this.#loaded = stored
        ? { override: true, quality: stored.quality, forceWebp: stored.forceWebp }
        : { override: false, ...defaults };
      this.#values = { ...this.#loaded };
      this.#status = "ready";
    } catch (error) {
      if (token !== this.#loadToken) return;
      this.#status = "unavailable";
      if (!(error instanceof MediaExceptionUnavailableError)) {
        throw error;
      }
    } finally {
      if (token === this.#loadToken) this.#notify();
    }
  }

  /**
   * Puts the editor in the 'unavailable' state without loading (for a host it cannot work with).
   * Any load still in flight is ignored.
   */
  markUnavailable(): void {
    this.#loadToken++;
    this.#status = "unavailable";
    this.#notify();
  }

  setValues(patch: Partial<OverrideValues>): void {
    if (this.#status !== "ready") return;
    let base = this.#values;
    // Turning the override on with nothing stored starts from the defaults (the patch still wins).
    if (patch.override === true && !base.override && !this.#storedId) {
      base = { ...base, ...this.#defaults };
    }
    const next = { ...base, ...patch };
    this.#values = next;
    this.#notify();
  }

  /**
   * Saves are serialized: a save called while another runs waits, then saves again only if still dirty.
   * A save belongs to the item loaded when it was called: if another item is loaded (or the editor is marked
   * unavailable) before it runs or while its request is in flight, it leaves the editor's state alone (a request
   * already sent still completes on the server).
   */
  save(mediaKey: string): Promise<void> {
    if (this.#status !== "ready") {
      return Promise.reject(new Error("Cannot save: the editor is not ready."));
    }
    if (!mediaKey) {
      return Promise.reject(new Error("Cannot save: a media key is required."));
    }

    const token = this.#loadToken;
    const run = this.#queue.then(() => this.#save(mediaKey, token));
    this.#queue = run.catch(() => undefined);
    return run;
  }

  async #save(mediaKey: string, token: number): Promise<void> {
    if (token !== this.#loadToken || !this.isDirty) return;

    // Snapshot what is sent: edits made while the request is in flight must stay dirty.
    const sent = { ...this.#values };
    const { override, quality, forceWebp } = sent;
    if (override) {
      const saved = this.#storedId
        ? await this.#api.update(this.#storedId, { quality, forceWebp })
        : await this.#api.create(mediaKey, { quality, forceWebp });
      if (token !== this.#loadToken) return;
      this.#storedId = saved.id;
    } else if (this.#storedId) {
      await this.#api.remove(this.#storedId);
      if (token !== this.#loadToken) return;
      this.#storedId = undefined;
    }

    this.#loaded = sent;
    this.#notify();
  }

  #notify(): void {
    for (const listener of [...this.#listeners]) listener();
  }
}
