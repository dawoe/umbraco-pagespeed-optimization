import { describe, expect, it, vi } from "vitest";
import {
  MediaExceptionEditor,
  MediaExceptionUnavailableError,
  type MediaExceptionApi,
  type StoredOverride,
} from "./media-exception-editor";

const DEFAULTS = { quality: 85, forceWebp: false };

interface FakeOptions {
  stored?: Record<string, StoredOverride>;
}

function createApi(options: FakeOptions = {}) {
  const calls: string[] = [];
  const stored = options.stored ?? {};
  const api = {
    calls,
    getDefaults: vi.fn(async () => {
      calls.push("getDefaults");
      return { ...DEFAULTS };
    }),
    getByMediaKey: vi.fn(async (mediaKey: string): Promise<StoredOverride | undefined> => {
      calls.push(`getByMediaKey:${mediaKey}`);
      return stored[mediaKey];
    }),
    create: vi.fn(async (mediaKey: string, values: { quality: number; forceWebp: boolean }) => {
      calls.push(`create:${mediaKey}:${values.quality}:${values.forceWebp}`);
      return { id: "new-id", ...values };
    }),
    update: vi.fn(async (id: string, values: { quality: number; forceWebp: boolean }) => {
      calls.push(`update:${id}:${values.quality}:${values.forceWebp}`);
      return { id, ...values };
    }),
    remove: vi.fn(async (id: string) => {
      calls.push(`remove:${id}`);
    }),
  };
  const typed: MediaExceptionApi = api;
  void typed;
  return api;
}

const existing: StoredOverride = { id: "id-1", quality: 60, forceWebp: true };

async function loaded(api = createApi({ stored: { "key-1": existing } }), key = "key-1") {
  const editor = new MediaExceptionEditor(api);
  await editor.load(key, false);
  return { editor, api };
}

describe("MediaExceptionEditor", () => {
  it("load_Existing_Override_Sets_Values_And_Is_Not_Dirty", async () => {
    const { editor } = await loaded();
    expect(editor.status).toBe("ready");
    expect(editor.values).toEqual({ override: true, quality: 60, forceWebp: true });
    expect(editor.defaults).toEqual(DEFAULTS);
    expect(editor.isDirty).toBe(false);
  });

  it("load_Without_Override_Uses_Defaults", async () => {
    const { editor } = await loaded(createApi());
    expect(editor.values).toEqual({ override: false, quality: 85, forceWebp: false });
    expect(editor.isDirty).toBe(false);
  });

  it("load_New_Item_Does_Not_Query_By_Key", async () => {
    const api = createApi({ stored: { "key-1": existing } });
    const editor = new MediaExceptionEditor(api);
    await editor.load("key-1", true);
    expect(api.getByMediaKey).not.toHaveBeenCalled();
    expect(editor.status).toBe("ready");
    expect(editor.values).toEqual({ override: false, quality: 85, forceWebp: false });
  });

  it("load_Another_Media_Key_Resets_State", async () => {
    const api = createApi({ stored: { "key-1": existing } });
    const editor = new MediaExceptionEditor(api);
    await editor.load("key-1", false);
    await editor.load("key-2", false);
    expect(editor.values).toEqual({ override: false, quality: 85, forceWebp: false });
    expect(editor.isDirty).toBe(false);
    editor.setValues({ override: true });
    await editor.save("key-2");
    expect(api.calls).toContain("create:key-2:85:false");
  });

  it("load_503_Sets_Status_Unavailable", async () => {
    const api = createApi();
    api.getByMediaKey.mockRejectedValueOnce(new MediaExceptionUnavailableError("503"));
    const editor = new MediaExceptionEditor(api);
    await editor.load("key-1", false);
    expect(editor.status).toBe("unavailable");

    const api2 = createApi();
    api2.getDefaults.mockRejectedValueOnce(new MediaExceptionUnavailableError("503"));
    const editor2 = new MediaExceptionEditor(api2);
    await editor2.load("key-1", false);
    expect(editor2.status).toBe("unavailable");
  });

  it("load_Other_Error_Sets_Unavailable_And_Rethrows", async () => {
    const api = createApi();
    api.getDefaults.mockRejectedValueOnce(new Error("boom"));
    const editor = new MediaExceptionEditor(api);
    await expect(editor.load("key-1", false)).rejects.toThrow("boom");
    expect(editor.status).toBe("unavailable");
  });

  it("load_Stale_Result_Does_Not_Overwrite_Newer", async () => {
    const api = createApi({ stored: { "key-2": { id: "id-2", quality: 30, forceWebp: false } } });
    let release!: (value: StoredOverride | undefined) => void;
    api.getByMediaKey.mockImplementationOnce(
      () => new Promise<StoredOverride | undefined>((resolve) => (release = resolve)),
    );
    const editor = new MediaExceptionEditor(api);
    const first = editor.load("key-1", false);
    await editor.load("key-2", false);
    release({ id: "id-1", quality: 99, forceWebp: true });
    await first;
    expect(editor.values).toEqual({ override: true, quality: 30, forceWebp: false });
    expect(editor.status).toBe("ready");
  });

  it("setValues_Makes_Dirty_And_Back_To_Loaded_Is_Clean", async () => {
    const { editor } = await loaded();
    editor.setValues({ quality: 70 });
    expect(editor.isDirty).toBe(true);
    editor.setValues({ quality: 60 });
    expect(editor.isDirty).toBe(false);
  });

  it("setValues_Off_Versus_Off_Is_Clean_Regardless_Of_Slider", async () => {
    const { editor } = await loaded(createApi());
    editor.setValues({ quality: 10, forceWebp: true });
    expect(editor.isDirty).toBe(false);
  });

  it("turning_On_Without_Stored_Override_Resets_To_Defaults", async () => {
    const { editor } = await loaded(createApi());
    editor.setValues({ quality: 10, forceWebp: true });
    editor.setValues({ override: true });
    expect(editor.values).toEqual({ override: true, quality: 85, forceWebp: false });
    expect(editor.isDirty).toBe(true);
  });

  it("save_Not_Dirty_Makes_No_Call", async () => {
    const { editor, api } = await loaded();
    api.calls.length = 0;
    await editor.save("key-1");
    expect(api.calls).toEqual([]);
  });

  it("save_On_Without_Stored_Creates_With_Given_Key", async () => {
    const { editor, api } = await loaded(createApi());
    editor.setValues({ override: true, quality: 50 });
    await editor.save("key-9");
    expect(api.create).toHaveBeenCalledWith("key-9", { quality: 50, forceWebp: false });
  });

  it("save_On_With_Stored_Updates", async () => {
    const { editor, api } = await loaded();
    editor.setValues({ quality: 40 });
    await editor.save("key-1");
    expect(api.update).toHaveBeenCalledWith("id-1", { quality: 40, forceWebp: true });
  });

  it("save_Off_With_Stored_Removes", async () => {
    const { editor, api } = await loaded();
    editor.setValues({ override: false });
    await editor.save("key-1");
    expect(api.remove).toHaveBeenCalledWith("id-1");
    expect(editor.isDirty).toBe(false);
    // After a delete there is no stored override: turning on again creates.
    editor.setValues({ override: true });
    await editor.save("key-1");
    expect(api.create).toHaveBeenCalledTimes(1);
  });

  it("save_Off_Without_Stored_Makes_No_Call", async () => {
    const { editor, api } = await loaded(createApi());
    editor.setValues({ override: true });
    editor.setValues({ override: false });
    await editor.save("key-1");
    expect(api.calls).toEqual(["getDefaults", "getByMediaKey:key-1"]);
  });

  it("save_Success_Makes_Clean", async () => {
    const { editor, api } = await loaded(createApi());
    editor.setValues({ override: true, quality: 50 });
    await editor.save("key-1");
    expect(editor.isDirty).toBe(false);
    expect(editor.values).toEqual({ override: true, quality: 50, forceWebp: false });
    // The created id is remembered, so the next save updates.
    editor.setValues({ quality: 55 });
    await editor.save("key-1");
    expect(api.update).toHaveBeenCalledWith("new-id", { quality: 55, forceWebp: false });
  });

  it("save_Failure_Throws_And_Keeps_Values_Dirty", async () => {
    const { editor, api } = await loaded();
    api.update.mockRejectedValueOnce(new Error("nope"));
    editor.setValues({ quality: 40 });
    await expect(editor.save("key-1")).rejects.toThrow("nope");
    expect(editor.isDirty).toBe(true);
    expect(editor.values.quality).toBe(40);
  });

  it("onChange_Notifies_On_Load_SetValues_And_Save", async () => {
    const api = createApi();
    const editor = new MediaExceptionEditor(api);
    const listener = vi.fn();
    const unsubscribe = editor.onChange(listener);
    await editor.load("key-1", false);
    const afterLoad = listener.mock.calls.length;
    expect(afterLoad).toBeGreaterThan(0);
    editor.setValues({ override: true });
    const afterSet = listener.mock.calls.length;
    expect(afterSet).toBeGreaterThan(afterLoad);
    await editor.save("key-1");
    expect(listener.mock.calls.length).toBeGreaterThan(afterSet);
    unsubscribe();
    const count = listener.mock.calls.length;
    editor.setValues({ quality: 1 });
    expect(listener.mock.calls.length).toBe(count);
  });

  it("save_Edit_During_Inflight_Save_Stays_Dirty", async () => {
    const { editor, api } = await loaded();
    let release!: (value: StoredOverride) => void;
    api.update.mockImplementationOnce(() => new Promise<StoredOverride>((resolve) => (release = resolve)));
    editor.setValues({ quality: 40 });
    const saving = editor.save("key-1");
    await vi.waitFor(() => expect(api.update).toHaveBeenCalled());
    editor.setValues({ quality: 30 });
    release({ id: "id-1", quality: 40, forceWebp: true });
    await saving;
    expect(editor.isDirty).toBe(true);
    expect(editor.values.quality).toBe(30);
    await editor.save("key-1");
    expect(api.update).toHaveBeenLastCalledWith("id-1", { quality: 30, forceWebp: true });
    expect(editor.isDirty).toBe(false);
  });

  it("save_Overlapping_Calls_Do_Not_Double_Create", async () => {
    const { editor, api } = await loaded(createApi());
    let release!: (value: StoredOverride) => void;
    api.create.mockImplementationOnce(() => new Promise<StoredOverride>((resolve) => (release = resolve)));
    editor.setValues({ override: true, quality: 50 });
    const first = editor.save("key-1");
    const second = editor.save("key-1");
    await vi.waitFor(() => expect(api.create).toHaveBeenCalled());
    release({ id: "new-id", quality: 50, forceWebp: false });
    await Promise.all([first, second]);
    expect(api.create).toHaveBeenCalledTimes(1);
    expect(api.update).not.toHaveBeenCalled();
  });

  it("save_Throws_When_Not_Ready", async () => {
    const api = createApi();
    const editor = new MediaExceptionEditor(api);
    const loading = editor.load("key-1", false);
    await expect(editor.save("key-1")).rejects.toThrow();
    await loading;

    const failing = createApi();
    failing.getDefaults.mockRejectedValueOnce(new MediaExceptionUnavailableError("503"));
    const unavailable = new MediaExceptionEditor(failing);
    await unavailable.load("key-1", false);
    await expect(unavailable.save("key-1")).rejects.toThrow();
  });

  it("save_Throws_On_Empty_Media_Key", async () => {
    const { editor } = await loaded(createApi());
    editor.setValues({ override: true });
    await expect(editor.save("")).rejects.toThrow();
  });

  it("setValues_Ignored_While_Loading", async () => {
    const editor = new MediaExceptionEditor(createApi());
    const loading = editor.load("key-1", false);
    editor.setValues({ override: true, quality: 10 });
    await loading;
    expect(editor.values).toEqual({ override: false, quality: 85, forceWebp: false });
  });

  it("markUnavailable_Sets_Status_Notifies_And_Ignores_Inflight_Load", async () => {
    const editor = new MediaExceptionEditor(createApi({ stored: { "key-1": { id: "id-1", quality: 40, forceWebp: true } } }));
    const listener = vi.fn();
    editor.onChange(listener);
    const loading = editor.load("key-1", false);

    editor.markUnavailable();
    await loading;

    expect(editor.status).toBe("unavailable");
    expect(listener).toHaveBeenCalled();
    editor.setValues({ override: true });
    expect(editor.values.override).toBe(false);
    await expect(editor.save("key-1")).rejects.toThrow();
  });
  it("save_Finishing_After_Switching_Media_Does_Not_Touch_The_New_Item", async () => {
    const api = createApi({ stored: { "key-1": existing } });
    let release!: (value: StoredOverride) => void;
    api.update.mockImplementationOnce(() => new Promise<StoredOverride>((resolve) => (release = resolve)));
    const editor = new MediaExceptionEditor(api);
    await editor.load("key-1", false);
    editor.setValues({ quality: 40 });
    const saving = editor.save("key-1");
    await vi.waitFor(() => expect(api.update).toHaveBeenCalled());

    await editor.load("key-2", false);
    release({ id: "id-1", quality: 40, forceWebp: true });
    await saving;

    expect(editor.values).toEqual({ override: false, quality: 85, forceWebp: false });
    expect(editor.isDirty).toBe(false);
    editor.setValues({ override: true, quality: 50 });
    await editor.save("key-2");
    expect(api.create).toHaveBeenCalledExactlyOnceWith("key-2", { quality: 50, forceWebp: false });
    expect(api.update).toHaveBeenCalledOnce();
  });

  it("save_Queued_Before_Switching_Media_Does_Not_Save_The_New_Item", async () => {
    const api = createApi({ stored: { "key-1": existing } });
    let release!: (value: StoredOverride) => void;
    api.update.mockImplementationOnce(() => new Promise<StoredOverride>((resolve) => (release = resolve)));
    const editor = new MediaExceptionEditor(api);
    await editor.load("key-1", false);
    editor.setValues({ quality: 40 });
    const first = editor.save("key-1");
    const queued = editor.save("key-1");
    await vi.waitFor(() => expect(api.update).toHaveBeenCalled());

    await editor.load("key-2", false);
    editor.setValues({ override: true, quality: 50 });
    release({ id: "id-1", quality: 40, forceWebp: true });
    await Promise.all([first, queued]);

    expect(api.create).not.toHaveBeenCalled();
    expect(api.update).toHaveBeenCalledOnce();
    expect(editor.isDirty).toBe(true);
  });
  it("isDirty_Is_False_After_A_Failed_Load_Of_Another_Item", async () => {
    const api = createApi({ stored: { "key-1": existing } });
    const editor = new MediaExceptionEditor(api);
    await editor.load("key-1", false);
    editor.setValues({ quality: 40 });
    expect(editor.isDirty).toBe(true);

    api.getByMediaKey.mockRejectedValueOnce(new MediaExceptionUnavailableError("503"));
    await editor.load("key-2", false);

    expect(editor.status).toBe("unavailable");
    expect(editor.isDirty).toBe(false);
  });

  it("isDirty_Is_False_While_Loading_And_When_Marked_Unavailable", async () => {
    const { editor } = await loaded();
    editor.setValues({ quality: 40 });

    const loading = editor.load("key-1", false);
    expect(editor.isDirty).toBe(false);
    await loading;

    editor.setValues({ quality: 40 });
    editor.markUnavailable();
    expect(editor.isDirty).toBe(false);
  });
});
