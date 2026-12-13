import { describe, expect, it } from "vitest";
import { toStoredOverride, unwrapResult, type ExecutedResult } from "./api-result";
import { empty, json, noContent, problem, sdkResult, STORAGE_UNAVAILABLE_BODY } from "./api.test-utils";
import { MediaExceptionUnavailableError } from "./media-exception-editor";

async function unwrap(respond: () => Response | Promise<Response>): Promise<unknown> {
  const executed = (await sdkResult(respond)) as ExecutedResult<unknown>;
  return unwrapResult(executed, "op");
}

async function caught(promise: Promise<unknown>): Promise<unknown> {
  try {
    await promise;
  } catch (error) {
    return error;
  }
  throw new Error("expected a rejection");
}

describe("unwrapResult (fixtures from the generated hey-api client)", () => {
  it("success_200_Returns_Data", async () => {
    await expect(unwrap(() => json({ id: "x", quality: 70, forceWebp: true }))).resolves.toEqual({
      id: "x",
      quality: 70,
      forceWebp: true,
    });
  });

  it("success_204_Returns_No_Body", async () => {
    // A 204 without Content-Type comes back as null (toStoredOverride also accepts {} for other parse modes).
    await expect(unwrap(noContent)).resolves.toBeNull();
  });

  it("http_503_With_ProblemDetails_Without_Status_Throws_Unavailable", async () => {
    const executed = (await sdkResult(() => problem(STORAGE_UNAVAILABLE_BODY, 503))) as ExecutedResult<unknown>;
    expect(executed.error).toEqual(STORAGE_UNAVAILABLE_BODY);
    expect(executed.response?.status).toBe(503);

    expect(await caught(unwrap(() => problem(STORAGE_UNAVAILABLE_BODY, 503)))).toBeInstanceOf(
      MediaExceptionUnavailableError,
    );
  });

  it("http_404_Throws_Plain_Error", async () => {
    const error = await caught(unwrap(() => empty(404)));
    expect(error).toBeInstanceOf(Error);
    expect(error).not.toBeInstanceOf(MediaExceptionUnavailableError);
    expect((error as Error).message).toContain("HTTP 404");
  });

  it("http_500_Throws_Plain_Error", async () => {
    const error = await caught(unwrap(() => problem({ title: "boom" }, 500)));
    expect(error).not.toBeInstanceOf(MediaExceptionUnavailableError);
    expect((error as Error).message).toContain("HTTP 500");
  });

  it("network_Error_Throws_Plain_Error", async () => {
    const executed = (await sdkResult(() => {
      throw new TypeError("Failed to fetch");
    })) as ExecutedResult<unknown>;
    expect(executed.response).toBeUndefined();
    expect(executed.error).toBeInstanceOf(TypeError);

    const error = await caught(
      unwrap(() => {
        throw new TypeError("Failed to fetch");
      }),
    );
    expect(error).toBeInstanceOf(Error);
    expect(error).not.toBeInstanceOf(MediaExceptionUnavailableError);
  });
});

describe("unwrapResult (errors tryExecute caught itself)", () => {
  it("umb_Api_Error_With_Status_503_Throws_Unavailable", () => {
    expect(() => unwrapResult({ error: { name: "UmbApiError", status: 503 } }, "op")).toThrow(
      MediaExceptionUnavailableError,
    );
  });

  it("other_Caught_Error_Throws_Plain_Error", () => {
    let error: unknown;
    try {
      unwrapResult({ error: { name: "UmbCancelError" } }, "op");
    } catch (e) {
      error = e;
    }
    expect(error).toBeInstanceOf(Error);
    expect(error).not.toBeInstanceOf(MediaExceptionUnavailableError);
  });
});

describe("toStoredOverride", () => {
  it("maps_Model_And_Converts_Quality", () => {
    expect(toStoredOverride({ id: "id-1", quality: "70", forceWebp: true })).toEqual({
      id: "id-1",
      quality: 70,
      forceWebp: true,
    });
  });

  it.each([null, undefined, {}])("no_Id_Means_No_Override (%s)", (model) => {
    expect(toStoredOverride(model)).toBeUndefined();
  });
});
