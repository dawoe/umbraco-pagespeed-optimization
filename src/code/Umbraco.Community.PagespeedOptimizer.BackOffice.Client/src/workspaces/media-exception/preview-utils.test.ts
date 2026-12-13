import { afterEach, describe, expect, it, vi } from "vitest";
import type { ExecutedResult } from "./api-result";
import { empty, json, sdkResult } from "./api.test-utils";
import { createLatestOnly, formatFileSize, loadImage, readPreviewUrls, shouldReloadServedToday } from "./preview-utils";

function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((r) => {
    resolve = r;
  });
  return { promise, resolve };
}

describe("formatFileSize", () => {
  it("formatFileSize_Bytes", () => {
    expect(formatFileSize(512)).toBe("512 B");
    expect(formatFileSize(0)).toBe("0 B");
    expect(formatFileSize(1023)).toBe("1023 B");
  });

  it("formatFileSize_Kilobytes_Rounded", () => {
    expect(formatFileSize(188416)).toBe("184 KB");
    expect(formatFileSize(1024)).toBe("1 KB");
  });

  it("formatFileSize_Megabytes_One_Decimal", () => {
    expect(formatFileSize(1258291)).toBe("1.2 MB");
    expect(formatFileSize(1024 * 1024)).toBe("1.0 MB");
  });
});

describe("createLatestOnly", () => {
  it("createLatestOnly_Marks_Superseded_Result", async () => {
    const latestOnly = createLatestOnly<string>();
    const first = deferred<string>();
    const second = deferred<string>();

    const firstResult = latestOnly(first.promise);
    const secondResult = latestOnly(second.promise);

    second.resolve("second");
    await expect(secondResult).resolves.toEqual({ value: "second", latest: true });

    first.resolve("first");
    await expect(firstResult).resolves.toEqual({ value: "first", latest: false });
  });

  it("createLatestOnly_Rethrows_Rejections", async () => {
    const latestOnly = createLatestOnly<string>();
    await expect(latestOnly(Promise.reject(new Error("boom")))).rejects.toThrow("boom");
  });
});

describe("loadImage", () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it("loadImage_Returns_Size_From_Blob", async () => {
    const createObjectURL = vi.spyOn(URL, "createObjectURL").mockReturnValue("blob:preview");
    const fetchFn = vi.fn(async () => new Response(new Uint8Array(1234), { status: 200 }));

    const result = await loadImage("/media/a.jpg?quality=40", fetchFn);

    expect(result).toEqual({ objectUrl: "blob:preview", size: 1234 });
    expect(fetchFn).toHaveBeenCalledWith("/media/a.jpg?quality=40", { credentials: "same-origin" });
    expect(createObjectURL).toHaveBeenCalledOnce();
  });

  it("loadImage_Throws_On_Non_OK", async () => {
    const createObjectURL = vi.spyOn(URL, "createObjectURL").mockReturnValue("blob:preview");
    const fetchFn = vi.fn(async () => new Response("", { status: 404 }));

    await expect(loadImage("/media/missing.jpg", fetchFn)).rejects.toThrow();
    expect(createObjectURL).not.toHaveBeenCalled();
  });
});

describe("readPreviewUrls (fixtures from the generated hey-api client)", () => {
  const read = async (respond: () => Response) =>
    readPreviewUrls((await sdkResult(respond)) as ExecutedResult<unknown>);

  it("readPreviewUrls_200_Returns_Urls", async () => {
    await expect(read(() => json({ servedTodayUrl: "/media/a.jpg?q=1", withOverrideUrl: "/media/a.jpg?q=2" })))
      .resolves.toEqual({ servedTodayUrl: "/media/a.jpg?q=1", withOverrideUrl: "/media/a.jpg?q=2" });
  });

  it("readPreviewUrls_404_Returns_Undefined", async () => {
    await expect(read(() => empty(404))).resolves.toBeUndefined();
  });

  it("readPreviewUrls_Other_Error_Throws", async () => {
    await expect(read(() => empty(500))).rejects.toThrow();
  });

  it("readPreviewUrls_200_Without_Urls_Throws", async () => {
    await expect(read(() => json({}))).rejects.toThrow();
  });
});

describe("shouldReloadServedToday", () => {
  it("shouldReloadServedToday_Same_Url_Shown_Does_Not_Reload", () => {
    expect(shouldReloadServedToday("url-a", { error: false }, "url-a")).toBe(false);
  });

  it("shouldReloadServedToday_Other_Url_Reloads", () => {
    expect(shouldReloadServedToday("url-a", { error: false }, "url-b")).toBe(true);
    expect(shouldReloadServedToday(undefined, { error: false }, "url-a")).toBe(true);
  });

  it("shouldReloadServedToday_Same_Url_In_Error_Retries", () => {
    expect(shouldReloadServedToday("url-a", { error: true }, "url-a")).toBe(true);
  });
});
