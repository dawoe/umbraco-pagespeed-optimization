import { MediaExceptionUnavailableError, type StoredOverride } from "./media-exception-editor";

/**
 * What `tryExecute(host, sdkCall({ throwOnError: false }))` resolves with. `tryExecute` returns the awaited
 * hey-api result as-is, which is flat: `{ data, request, response }` on success, `{ error, request, response }`
 * on an HTTP error (`response` is undefined when fetch itself failed). When the promise rejects instead,
 * `tryExecute` returns only `{ error }` (an `UmbApiError` / `UmbCancelError`).
 */
export interface ExecutedResult<T> {
  data?: T;
  error?: unknown;
  response?: { status: number; ok: boolean };
}

const SERVICE_UNAVAILABLE = 503;

function statusOf(error: unknown): number | undefined {
  if (typeof error !== "object" || error === null) return undefined;
  const status = (error as { status?: unknown }).status;
  return typeof status === "number" ? status : undefined;
}

/**
 * Returns the response body, or throws: `MediaExceptionUnavailableError` for HTTP 503, `Error` for anything
 * else that failed. The 503 body (ProblemDetails with only a title and detail) carries no status of its own,
 * so the status is read from the response; `statusOf(error)` covers errors `tryExecute` caught itself.
 */
export function unwrapResult<T>(executed: ExecutedResult<T>, operation: string): T | undefined {
  const status = executed.response?.status;
  if (status === SERVICE_UNAVAILABLE || statusOf(executed.error) === SERVICE_UNAVAILABLE) {
    throw new MediaExceptionUnavailableError(`${operation}: storage unavailable.`);
  }
  if (executed.error !== undefined || !executed.response?.ok) {
    throw new Error(`${operation} failed${status ? ` (HTTP ${status})` : ""}.`, { cause: executed.error });
  }
  return executed.data;
}

/** The response model fields the editor needs. Quality comes as `number | string` from the generated types. */
export interface MediaExceptionModel {
  id: string;
  quality: number | string;
  forceWebp: boolean;
}

/**
 * Maps a response body to a stored override. "No override" arrives as HTTP 204, which the generated client
 * returns as `null` (or `{}`, depending on how it parses), so anything without an id is treated as none.
 */
export function toStoredOverride(model: Partial<MediaExceptionModel> | null | undefined): StoredOverride | undefined {
  if (!model?.id) return undefined;
  return { id: model.id, quality: Number(model.quality), forceWebp: model.forceWebp === true };
}
