import { unwrapResult, type ExecutedResult } from "./api-result";

const KB = 1024;
const MB = KB * KB;
const NOT_FOUND = 404;

/** Formats a byte count base 1024: "512 B", whole kilobytes "184 KB", one-decimal megabytes "1.2 MB". */
export function formatFileSize(bytes: number): string {
  if (bytes < KB) return `${bytes} B`;
  if (bytes < MB) return `${Math.round(bytes / KB)} KB`;
  return `${(bytes / MB).toFixed(1)} MB`;
}

/**
 * Returns a wrapper that tags each awaited result with whether it belongs to the most recent call, so a
 * slow, superseded response never replaces a newer one. Rejections are passed through unchanged.
 */
export function createLatestOnly<T>(): (promise: Promise<T>) => Promise<{ value: T; latest: boolean }> {
  let counter = 0;
  return async (promise) => {
    const call = ++counter;
    const value = await promise;
    return { value, latest: call === counter };
  };
}

/** The subset of `fetch` that `loadImage` uses. */
export type FetchFn = (input: string, init?: RequestInit) => Promise<Response>;

/**
 * Downloads an image and returns an object URL for it plus its size in bytes, so the size shown is that of the
 * very download that is displayed. The caller owns the object URL and must revoke it.
 */
export async function loadImage(url: string, fetchFn: FetchFn = fetch): Promise<{ objectUrl: string; size: number }> {
  const response = await fetchFn(url, { credentials: "same-origin" });
  if (!response.ok) throw new Error(`Loading the preview image failed (HTTP ${response.status}).`);
  const blob = await response.blob();
  return { objectUrl: URL.createObjectURL(blob), size: blob.size };
}

/** The two preview URLs the preview endpoint returns. */
export interface PreviewUrls {
  servedTodayUrl: string;
  withOverrideUrl: string;
}

/**
 * Reads the preview endpoint's result (as `tryExecute` returns it): the URLs, `undefined` for HTTP 404 (the media
 * has no supported image file), or throws for any other failure.
 */
export function readPreviewUrls(executed: ExecutedResult<unknown>): PreviewUrls | undefined {
  if (executed.response?.status === NOT_FOUND) return undefined;
  const data = unwrapResult<Partial<PreviewUrls>>(executed as ExecutedResult<Partial<PreviewUrls>>, "Loading the preview");
  if (typeof data?.servedTodayUrl !== "string" || typeof data.withOverrideUrl !== "string") {
    throw new Error("Loading the preview returned no URLs.");
  }
  return { servedTodayUrl: data.servedTodayUrl, withOverrideUrl: data.withOverrideUrl };
}

/**
 * Whether the "As served today" side must download its image again: when the endpoint returned another URL than
 * the one it shows or loads, or when its last download failed (so a transient failure is retried).
 */
export function shouldReloadServedToday(
  currentUrl: string | undefined,
  side: { error: boolean },
  nextUrl: string,
): boolean {
  return nextUrl !== currentUrl || side.error;
}
