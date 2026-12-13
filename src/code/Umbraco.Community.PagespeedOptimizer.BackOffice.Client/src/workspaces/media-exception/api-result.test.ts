import { describe, expect, it } from "vitest";
import { toStoredOverride, unwrapResult } from "./api-result";
import { MediaExceptionUnavailableError } from "./media-exception-editor";

const ok = (status = 200) => ({ status, ok: true });
const failed = (status: number) => ({ status, ok: false });

describe("unwrapResult", () => {
  it("success_Returns_Data", () => {
    expect(unwrapResult({ data: { data: { a: 1 }, response: ok() } }, "op")).toEqual({ a: 1 });
  });

  it("no_Content_Returns_Data_As_Given", () => {
    expect(unwrapResult({ data: { data: {}, response: ok(204) } }, "op")).toEqual({});
  });

  it("http_503_Throws_Unavailable", () => {
    expect(() =>
      unwrapResult({ data: { error: { title: "x" }, response: failed(503) } }, "op"),
    ).toThrow(MediaExceptionUnavailableError);
  });

  it("other_Http_Error_Throws_Plain_Error", () => {
    let caught: unknown;
    try {
      unwrapResult({ data: { error: { title: "x" }, response: failed(500) } }, "op");
    } catch (error) {
      caught = error;
    }
    expect(caught).toBeInstanceOf(Error);
    expect(caught).not.toBeInstanceOf(MediaExceptionUnavailableError);
    expect((caught as Error).message).toContain("HTTP 500");
  });

  it("sdk_Error_Without_Response_Throws_Plain_Error", () => {
    expect(() => unwrapResult({ data: { error: new TypeError("network") } }, "op")).toThrow(Error);
  });

  it("try_Execute_Error_With_Status_503_Throws_Unavailable", () => {
    expect(() => unwrapResult({ error: { name: "UmbApiError", status: 503 } }, "op")).toThrow(
      MediaExceptionUnavailableError,
    );
  });

  it("try_Execute_Error_Throws_Plain_Error", () => {
    let caught: unknown;
    try {
      unwrapResult({ error: { name: "UmbApiError", status: 0 } }, "op");
    } catch (error) {
      caught = error;
    }
    expect(caught).toBeInstanceOf(Error);
    expect(caught).not.toBeInstanceOf(MediaExceptionUnavailableError);
  });

  it("missing_Result_Throws_Plain_Error", () => {
    expect(() => unwrapResult({}, "op")).toThrow(Error);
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
