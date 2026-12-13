// Test-only helpers: real hey-api results, produced by the generated client against a fake fetch.
import { createClient, createConfig } from "../../api/client";

export const STORAGE_UNAVAILABLE_BODY = {
  // What MediaExceptionManagementApiController.StorageUnavailable() sends: Title and Detail only, no status.
  title: "Media exceptions are unavailable",
  detail: "The Page Speed Optimizer could not prepare its database table. See the log for details.",
};

export const json = (body: unknown, status = 200): Response =>
  new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });

export const noContent = (): Response => new Response(null, { status: 204 });

export const problem = (body: unknown, status: number): Response =>
  new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/problem+json" } });

export const empty = (status: number): Response => new Response("", { status });

/** Behaves like Umbraco's `tryExecute`: the awaited value as-is, or `{ error }` when the promise rejects. */
export async function tryExecuteLike<T>(promise: Promise<T>): Promise<T | { error: unknown }> {
  try {
    return await promise;
  } catch (error) {
    return { error };
  }
}

/**
 * Runs one GET through the generated hey-api client. The client is configured like the backoffice one
 * (`throwOnError: true`), and the call overrides it with `throwOnError: false` exactly as the adapter does.
 */
export function sdkResult(respond: () => Response | Promise<Response>): Promise<unknown> {
  const client = createClient(
    createConfig({
      baseUrl: "http://test",
      throwOnError: true,
      fetch: async () => respond(),
    }),
  );
  return tryExecuteLike(client.get({ url: "/endpoint", throwOnError: false }));
}
