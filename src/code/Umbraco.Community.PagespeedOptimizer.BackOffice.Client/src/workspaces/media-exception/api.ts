import { PageSpeedOptimizer } from "../../api";
import type { UmbControllerHost } from "@umbraco-cms/backoffice/controller-api";
import { tryExecute } from "@umbraco-cms/backoffice/resources";
import { toStoredOverride, unwrapResult, type ExecutedResult } from "./api-result";
import type { MediaExceptionApi, StoredOverride } from "./media-exception-editor";

/**
 * Runs an SDK call without Umbraco's error notifications; the editor and the save hook report failures.
 * The SDK is called with `throwOnError: false` so the HTTP status stays readable on the response
 * (the backoffice client config would otherwise make it throw the bare response body). `tryExecute`
 * returns the flat hey-api result (`{ data, error, request, response }`) as-is.
 */
async function execute<T>(host: UmbControllerHost, request: Promise<unknown>, operation: string): Promise<T | undefined> {
  const executed = await tryExecute(host, request, { disableNotifications: true });
  return unwrapResult<T>(executed as ExecutedResult<T>, operation);
}

function required(override: StoredOverride | undefined, operation: string): StoredOverride {
  if (!override) throw new Error(`${operation} returned no media exception.`);
  return override;
}

/** Adapter from the editor's `MediaExceptionApi` to the generated management API SDK. */
export function createMediaExceptionApi(host: UmbControllerHost): MediaExceptionApi {
  return {
    async getDefaults() {
      const data = await execute<{ defaultImageQuality: number | string; forceWebP: boolean }>(
        host,
        PageSpeedOptimizer.getMediaExceptionDefaultValues({ throwOnError: false }),
        "Loading the default image optimization values",
      );
      if (!data) throw new Error("Loading the default image optimization values returned nothing.");
      return { quality: Number(data.defaultImageQuality), forceWebp: data.forceWebP === true };
    },

    async getByMediaKey(mediaKey) {
      const data = await execute<Parameters<typeof toStoredOverride>[0]>(
        host,
        PageSpeedOptimizer.getMediaExceptionByMediaKeyByMediaKey({ path: { mediaKey }, throwOnError: false }),
        "Loading the media exception",
      );
      return toStoredOverride(data);
    },

    async create(mediaKey, values) {
      const operation = "Creating the media exception";
      const data = await execute<Parameters<typeof toStoredOverride>[0]>(
        host,
        PageSpeedOptimizer.postMediaException({ body: { mediaKey, ...values }, throwOnError: false }),
        operation,
      );
      return required(toStoredOverride(data), operation);
    },

    async update(id, values) {
      const operation = "Updating the media exception";
      const data = await execute<Parameters<typeof toStoredOverride>[0]>(
        host,
        PageSpeedOptimizer.putMediaExceptionById({ path: { id }, body: values, throwOnError: false }),
        operation,
      );
      return required(toStoredOverride(data), operation);
    },

    async remove(id) {
      await execute<unknown>(
        host,
        PageSpeedOptimizer.deleteMediaExceptionById({ path: { id }, throwOnError: false }),
        "Deleting the media exception",
      );
    },
  };
}
