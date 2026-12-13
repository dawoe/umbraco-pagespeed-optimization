import { MediaExceptionUnavailableError, type StoredOverride } from "./media-exception-editor";

/** The fields of a hey-api SDK result (called with `throwOnError: false`) the adapter reads. */
export interface SdkResult<T> {
  data?: T;
  error?: unknown;
  response?: { status: number; ok: boolean };
}

/** What `tryExecute` resolves with: the SDK result, or the error it caught (network failure, cancel, ...). */
export interface ExecutedResult<T> {
  data?: SdkResult<T>;
  error?: unknown;
}

const SERVICE_UNAVAILABLE = 503;

function statusOf(error: unknown): number | undefined {
  if (typeof error !== "object" || error === null) return undefined;
  const status = (error as { status?: unknown }).status;
  return typeof status === "number" ? status : undefined;
}

/**
 * Turns the outcome of `tryExecute(host, sdkCall({ throwOnError: false }))` into the response body,
 * or throws: `MediaExceptionUnavailableError` for HTTP 503, `Error` for anything else that failed.
 */
export function unwrapResult<T>(executed: ExecutedResult<T>, operation: string): T | undefined {
  if (executed.error !== undefined) {
    if (statusOf(executed.error) === SERVICE_UNAVAILABLE) {
      throw new MediaExceptionUnavailableError(`${operation}: storage unavailable.`);
    }
    throw new Error(`${operation} failed.`, { cause: executed.error });
  }

  const result = executed.data;
  const status = result?.response?.status;
  if (status === SERVICE_UNAVAILABLE) {
    throw new MediaExceptionUnavailableError(`${operation}: storage unavailable.`);
  }
  if (!result || result.error !== undefined || !result.response?.ok) {
    throw new Error(`${operation} failed${status ? ` (HTTP ${status})` : ""}.`, { cause: result?.error });
  }
  return result.data;
}

/** The response model fields the editor needs. Quality comes as `number | string` from the generated types. */
export interface MediaExceptionModel {
  id: string;
  quality: number | string;
  forceWebp: boolean;
}

/**
 * Maps a response body to a stored override. "No override" arrives as an empty body (HTTP 204 becomes `{}`)
 * or `null`, so anything without an id is treated as none.
 */
export function toStoredOverride(model: Partial<MediaExceptionModel> | null | undefined): StoredOverride | undefined {
  if (!model?.id) return undefined;
  return { id: model.id, quality: Number(model.quality), forceWebp: model.forceWebp === true };
}
