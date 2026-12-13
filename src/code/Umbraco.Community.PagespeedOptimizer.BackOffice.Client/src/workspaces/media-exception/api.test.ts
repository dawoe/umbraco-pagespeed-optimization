import { beforeEach, describe, expect, it, vi } from "vitest";
import { empty, json, noContent, problem, STORAGE_UNAVAILABLE_BODY } from "./api.test-utils";
import { MediaExceptionUnavailableError } from "./media-exception-editor";

const fake = vi.hoisted(() => ({
  respond: (_request: Request): Response | Promise<Response> => new Response(null, { status: 500 }),
  requests: [] as Array<{ method: string; path: string; body: string }>,
}));

// The generated client's config, as the backoffice gives it (throwOnError: true), but with a fake fetch.
vi.mock("../../hey-api", () => ({
  createClientConfig: (config: object) => ({
    ...config,
    baseUrl: "http://test",
    throwOnError: true,
    fetch: async (request: Request) => {
      fake.requests.push({
        method: request.method,
        path: new URL(request.url).pathname,
        body: request.body ? await request.clone().text() : "",
      });
      return fake.respond(request);
    },
  }),
}));

// Umbraco's tryExecute: the awaited value as-is, or { error } when the promise rejects.
vi.mock("@umbraco-cms/backoffice/resources", () => ({
  tryExecute: async (_host: unknown, promise: Promise<unknown>) => {
    try {
      return await promise;
    } catch (error) {
      return { error };
    }
  },
}));

const { createMediaExceptionApi } = await import("./api");
const api = createMediaExceptionApi({} as never);
const BASE = "/umbraco/pagespeed-optimizer/v1/media-exception";

describe("createMediaExceptionApi", () => {
  beforeEach(() => {
    fake.requests.length = 0;
  });

  it("getDefaults_Maps_The_Response", async () => {
    fake.respond = () => json({ defaultImageQuality: "80", forceWebP: true, enabled: true });

    await expect(api.getDefaults()).resolves.toEqual({ quality: 80, forceWebp: true });
    expect(fake.requests).toEqual([{ method: "GET", path: `${BASE}/default-values`, body: "" }]);
  });

  it("getByMediaKey_Returns_The_Stored_Override", async () => {
    fake.respond = () => json({ id: "id-1", mediaKey: "m", quality: 60, forceWebp: false });

    await expect(api.getByMediaKey("m")).resolves.toEqual({ id: "id-1", quality: 60, forceWebp: false });
    expect(fake.requests[0].path).toBe(`${BASE}/by-media-key/m`);
  });

  it("getByMediaKey_No_Content_Means_No_Override", async () => {
    fake.respond = noContent;

    await expect(api.getByMediaKey("m")).resolves.toBeUndefined();
  });

  it("getByMediaKey_503_Rejects_With_Unavailable", async () => {
    fake.respond = () => problem(STORAGE_UNAVAILABLE_BODY, 503);

    await expect(api.getByMediaKey("m")).rejects.toBeInstanceOf(MediaExceptionUnavailableError);
  });

  it("getByMediaKey_403_Rejects_And_Is_Not_Treated_As_No_Override", async () => {
    fake.respond = () => empty(403);

    const result = api.getByMediaKey("m");
    await expect(result).rejects.toThrow(/HTTP 403/);
    await expect(result).rejects.not.toBeInstanceOf(MediaExceptionUnavailableError);
  });

  it("create_403_Rejects", async () => {
    fake.respond = () => empty(403);

    await expect(api.create("m", { quality: 70, forceWebp: false })).rejects.toThrow(/HTTP 403/);
  });

  it("create_Posts_And_Maps_The_Response", async () => {
    fake.respond = () => json({ id: "new", mediaKey: "m", quality: 70, forceWebp: true }, 201);

    await expect(api.create("m", { quality: 70, forceWebp: true })).resolves.toEqual({
      id: "new",
      quality: 70,
      forceWebp: true,
    });
    expect(fake.requests[0].method).toBe("POST");
    expect(fake.requests[0].path).toBe(BASE);
    expect(JSON.parse(fake.requests[0].body)).toEqual({ mediaKey: "m", quality: 70, forceWebp: true });
  });

  it("update_Puts_And_Maps_The_Response", async () => {
    fake.respond = () => json({ id: "id-1", mediaKey: "m", quality: 50, forceWebp: false });

    await expect(api.update("id-1", { quality: 50, forceWebp: false })).resolves.toEqual({
      id: "id-1",
      quality: 50,
      forceWebp: false,
    });
    expect(fake.requests[0].method).toBe("PUT");
    expect(fake.requests[0].path).toBe(`${BASE}/id-1`);
  });

  it("update_503_Rejects_With_Unavailable", async () => {
    fake.respond = () => problem(STORAGE_UNAVAILABLE_BODY, 503);

    await expect(api.update("id-1", { quality: 50, forceWebp: false })).rejects.toBeInstanceOf(
      MediaExceptionUnavailableError,
    );
  });

  it("remove_Deletes", async () => {
    fake.respond = () => new Response(null, { status: 200 });

    await expect(api.remove("id-1")).resolves.toBeUndefined();
    expect(fake.requests[0]).toEqual({ method: "DELETE", path: `${BASE}/id-1`, body: "" });
  });

  it("remove_Server_Error_Rejects_With_Plain_Error", async () => {
    fake.respond = () => problem({ title: "boom" }, 500);

    const error = await api.remove("id-1").catch((e: unknown) => e);
    expect(error).toBeInstanceOf(Error);
    expect(error).not.toBeInstanceOf(MediaExceptionUnavailableError);
  });

  it("network_Failure_Rejects_With_Plain_Error", async () => {
    fake.respond = () => {
      throw new TypeError("Failed to fetch");
    };

    const error = await api.getDefaults().catch((e: unknown) => e);
    expect(error).toBeInstanceOf(Error);
    expect(error).not.toBeInstanceOf(MediaExceptionUnavailableError);
  });
});
