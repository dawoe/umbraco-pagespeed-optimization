import { describe, expect, it, vi } from "vitest";
import { createLoadTrigger } from "./load-trigger";
import { MediaExceptionEditor, type StoredOverride } from "./media-exception-editor";
import { installSaveHook, type SaveHookCallbacks, type SaveHookHost } from "./save-hook";

interface FakeHost extends SaveHookHost {
  unique: string | undefined;
  hasChanges: boolean;
  calls: string[];
}

function createHost(options: { unique?: string; performError?: unknown; submitError?: unknown } = {}) {
  const host: FakeHost = {
    unique: options.unique ?? "media-key",
    hasChanges: false,
    calls: [],
    performCreateOrUpdate: vi.fn(async function (this: FakeHost, ...args: unknown[]) {
      this.calls.push(`perform:${args.join(",")}`);
      if (options.performError !== undefined) throw options.performError;
      return "perform-result";
    }),
    getHasUnpersistedChanges: vi.fn(function (this: FakeHost) {
      return this.hasChanges;
    }),
    requestSubmit: vi.fn(async function (this: FakeHost) {
      this.calls.push("submit");
      if (options.submitError !== undefined) throw options.submitError;
    }),
    getUnique() {
      return this.unique;
    },
  };
  return host;
}

function createEditor(host: { calls: string[] }, options: { dirty?: boolean; saveError?: unknown } = {}) {
  const editor = {
    isDirty: options.dirty ?? false,
    save: vi.fn(async (mediaKey: string) => {
      host.calls.push(`save:${mediaKey}`);
      if (options.saveError !== undefined) throw options.saveError;
      editor.isDirty = false;
    }),
  };
  return editor;
}

function createCallbacks() {
  return {
    onSaveFailed: vi.fn<SaveHookCallbacks["onSaveFailed"]>(),
    onTripwire: vi.fn<SaveHookCallbacks["onTripwire"]>(),
  };
}

function gate() {
  let release!: () => void;
  const promise = new Promise<void>((resolve) => {
    release = resolve;
  });
  return { promise, release };
}

describe("installSaveHook", () => {
  it.each(["performCreateOrUpdate", "getHasUnpersistedChanges"] as const)(
    "missing_Methods_Install_Nothing (%s)",
    (missing) => {
      const host = createHost();
      delete host[missing];
      const before = { ...host };
      const editor = createEditor(host, { dirty: true });

      const hook = installSaveHook(host, editor, createCallbacks());

      expect(hook.installed).toBe(false);
      expect({ ...host }).toEqual(before);
      expect(host.requestSubmit).toBe(before.requestSubmit);
      hook.uninstall();
      expect({ ...host }).toEqual(before);
    },
  );

  it("save_Runs_Original_Then_Editor_Save_With_Unique_Read_After_Original", async () => {
    const host = createHost({ unique: "new-key" });
    const original = host.performCreateOrUpdate!;
    host.performCreateOrUpdate = vi.fn(async function (this: FakeHost, ...args: unknown[]) {
      const result = await original.apply(this, args);
      this.unique = "server-key";
      return result;
    });
    const editor = createEditor(host, { dirty: true });

    const hook = installSaveHook(host, editor, createCallbacks());
    const result = await host.performCreateOrUpdate!("variant", "data");

    expect(hook.installed).toBe(true);
    expect(result).toBe("perform-result");
    expect(host.calls).toEqual(["perform:variant,data", "save:server-key"]);
  });

  it("override_Only_Change_Is_Saved", async () => {
    const host = createHost();
    const editor = createEditor(host, { dirty: true });

    installSaveHook(host, editor, createCallbacks());
    await host.performCreateOrUpdate!();

    expect(editor.save).toHaveBeenCalledWith("media-key");
    expect(host.calls).toEqual(["perform:", "save:media-key"]);
  });

  it("not_Dirty_Does_Not_Call_Editor_Save", async () => {
    const host = createHost();
    const editor = createEditor(host, { dirty: false });

    installSaveHook(host, editor, createCallbacks());
    await host.performCreateOrUpdate!();

    expect(editor.save).not.toHaveBeenCalled();
    expect(host.calls).toEqual(["perform:"]);
  });

  it("original_Failure_Skips_Editor_Save_And_Rethrows", async () => {
    const failure = new Error("media save failed");
    const host = createHost({ performError: failure });
    const editor = createEditor(host, { dirty: true });
    const callbacks = createCallbacks();

    installSaveHook(host, editor, callbacks);

    await expect(host.performCreateOrUpdate!()).rejects.toBe(failure);
    expect(editor.save).not.toHaveBeenCalled();
    expect(callbacks.onSaveFailed).not.toHaveBeenCalled();
  });

  it("editor_Save_Failure_Calls_OnSaveFailed_And_Rethrows", async () => {
    const failure = new Error("override save failed");
    const host = createHost();
    const editor = createEditor(host, { dirty: true, saveError: failure });
    const callbacks = createCallbacks();

    installSaveHook(host, editor, callbacks);

    await expect(host.performCreateOrUpdate!()).rejects.toBe(failure);
    expect(host.calls).toEqual(["perform:", "save:media-key"]);
    expect(callbacks.onSaveFailed).toHaveBeenCalledOnce();
    expect(callbacks.onSaveFailed).toHaveBeenCalledWith(failure);
  });

  it.each([
    [false, false, false],
    [true, false, true],
    [false, true, true],
    [true, true, true],
  ])("unpersisted_Changes_Combines_Original_And_Editor (host %s, editor %s)", (hostChanges, dirty, expected) => {
    const host = createHost();
    host.hasChanges = hostChanges;
    const editor = createEditor(host, { dirty });

    installSaveHook(host, editor, createCallbacks());

    expect(host.getHasUnpersistedChanges!()).toBe(expected);
  });

  it("tripwire_Fires_When_Submit_Resolves_Without_Hook_Running_While_Dirty", async () => {
    const host = createHost();
    const editor = createEditor(host, { dirty: true });
    const callbacks = createCallbacks();

    installSaveHook(host, editor, callbacks);
    await host.requestSubmit!();

    expect(host.calls).toEqual(["submit"]);
    expect(callbacks.onTripwire).toHaveBeenCalledOnce();
  });

  it("tripwire_Silent_When_Hook_Ran", async () => {
    const host = createHost();
    const editor = createEditor(host, { dirty: true });
    // An edit lands while the save is in flight, so the editor is still dirty afterwards:
    // only "the hook ran" keeps the tripwire silent.
    editor.save.mockImplementation(async (mediaKey: string) => {
      host.calls.push(`save:${mediaKey}`);
    });
    host.requestSubmit = vi.fn(async function (this: FakeHost) {
      this.calls.push("submit");
      await this.performCreateOrUpdate!();
    });
    const callbacks = createCallbacks();

    installSaveHook(host, editor, callbacks);
    await host.requestSubmit!();

    expect(host.calls).toEqual(["submit", "perform:", "save:media-key"]);
    expect(editor.isDirty).toBe(true);
    expect(callbacks.onTripwire).not.toHaveBeenCalled();
  });

  it("tripwire_Silent_When_Submit_Rejects", async () => {
    const failure = new Error("validation failed");
    const host = createHost({ submitError: failure });
    const editor = createEditor(host, { dirty: true });
    const callbacks = createCallbacks();

    installSaveHook(host, editor, callbacks);

    await expect(host.requestSubmit!()).rejects.toBe(failure);
    expect(callbacks.onTripwire).not.toHaveBeenCalled();
  });

  it("tripwire_Silent_When_Not_Dirty", async () => {
    const host = createHost();
    const editor = createEditor(host, { dirty: false });
    const callbacks = createCallbacks();

    installSaveHook(host, editor, callbacks);
    await host.requestSubmit!();

    expect(callbacks.onTripwire).not.toHaveBeenCalled();
  });

  it("tripwire_Silent_When_Editor_Became_Clean_During_Submit", async () => {
    const host = createHost();
    const editor = createEditor(host, { dirty: true });
    host.requestSubmit = vi.fn(async () => {
      editor.isDirty = false;
    });
    const callbacks = createCallbacks();

    installSaveHook(host, editor, callbacks);
    await host.requestSubmit!();

    expect(callbacks.onTripwire).not.toHaveBeenCalled();
  });

  it("tripwire_Tracks_Each_Submit_Separately", async () => {
    const host = createHost();
    const editor = createEditor(host, { dirty: true });
    // The override save never makes the editor clean, so only "did the hook run" decides.
    editor.save.mockImplementation(async () => undefined);
    const callbacks = createCallbacks();
    const first = gate();
    let submitCount = 0;
    host.requestSubmit = vi.fn(async function (this: FakeHost) {
      submitCount++;
      if (submitCount === 1) {
        // First submit runs the hook, then is still busy when the second one starts.
        await this.performCreateOrUpdate!();
        await first.promise;
      }
      // Second submit never reaches performCreateOrUpdate.
    });

    installSaveHook(host, editor, callbacks);
    const firstSubmit = host.requestSubmit!();
    await host.requestSubmit!();
    expect(callbacks.onTripwire).toHaveBeenCalledOnce();

    first.release();
    await firstSubmit;
    expect(callbacks.onTripwire).toHaveBeenCalledOnce();
  });

  it("tripwire_Silent_For_Every_Submit_In_Flight_When_Hook_Runs", async () => {
    const host = createHost();
    const editor = createEditor(host, { dirty: true });
    editor.save.mockImplementation(async () => undefined);
    const callbacks = createCallbacks();
    const first = gate();
    let submitCount = 0;
    host.requestSubmit = vi.fn(async function (this: FakeHost) {
      submitCount++;
      if (submitCount === 1) {
        await first.promise;
        return;
      }
      await this.performCreateOrUpdate!();
    });

    installSaveHook(host, editor, callbacks);
    const firstSubmit = host.requestSubmit!();
    await host.requestSubmit!();
    first.release();
    await firstSubmit;

    // Which overlapping submit reached the hook cannot be told apart, so none raises a false alarm.
    expect(callbacks.onTripwire).not.toHaveBeenCalled();
  });

  it("submit_Result_Is_Passed_Through", async () => {
    const host = createHost();
    host.requestSubmit = vi.fn(async () => "submit-result" as unknown as void);
    const editor = createEditor(host, { dirty: false });

    installSaveHook(host, editor, createCallbacks());

    await expect(host.requestSubmit!()).resolves.toBe("submit-result");
  });

  it("missing_RequestSubmit_Still_Installs_Without_Tripwire", async () => {
    const host = createHost();
    delete host.requestSubmit;
    const editor = createEditor(host, { dirty: true });

    const hook = installSaveHook(host, editor, createCallbacks());

    expect(hook.installed).toBe(true);
    expect("requestSubmit" in host).toBe(false);
    hook.uninstall();
    expect("requestSubmit" in host).toBe(false);
  });

  it("uninstall_Restores_Originals", async () => {
    const host = createHost();
    const before = {
      performCreateOrUpdate: host.performCreateOrUpdate,
      getHasUnpersistedChanges: host.getHasUnpersistedChanges,
      requestSubmit: host.requestSubmit,
    };
    const editor = createEditor(host, { dirty: true });
    const callbacks = createCallbacks();

    const hook = installSaveHook(host, editor, callbacks);
    expect(host.performCreateOrUpdate).not.toBe(before.performCreateOrUpdate);
    expect(host.getHasUnpersistedChanges).not.toBe(before.getHasUnpersistedChanges);
    expect(host.requestSubmit).not.toBe(before.requestSubmit);

    hook.uninstall();

    expect(host.performCreateOrUpdate).toBe(before.performCreateOrUpdate);
    expect(host.getHasUnpersistedChanges).toBe(before.getHasUnpersistedChanges);
    expect(host.requestSubmit).toBe(before.requestSubmit);
    expect(host.getHasUnpersistedChanges!()).toBe(false);
    await host.performCreateOrUpdate!();
    await host.requestSubmit!();
    expect(editor.save).not.toHaveBeenCalled();
    expect(callbacks.onTripwire).not.toHaveBeenCalled();
  });

  it("uninstall_Restores_Prototype_Methods_By_Deleting_Own_Properties", async () => {
    class PrototypeHost implements SaveHookHost {
      unique = "media-key";
      calls: string[] = [];
      async performCreateOrUpdate(): Promise<unknown> {
        this.calls.push("perform");
        return undefined;
      }
      getHasUnpersistedChanges(): boolean {
        return false;
      }
      async requestSubmit(): Promise<void> {
        this.calls.push("submit");
      }
      getUnique(): string | undefined {
        return this.unique;
      }
    }
    const host = new PrototypeHost();
    const editor = createEditor(host, { dirty: true });

    const hook = installSaveHook(host, editor, createCallbacks());
    expect(Object.hasOwn(host, "performCreateOrUpdate")).toBe(true);
    expect(Object.hasOwn(host, "getHasUnpersistedChanges")).toBe(true);
    expect(Object.hasOwn(host, "requestSubmit")).toBe(true);
    expect(host.getHasUnpersistedChanges()).toBe(true);
    await host.performCreateOrUpdate();
    expect(host.calls).toEqual(["perform", "save:media-key"]);

    hook.uninstall();

    expect(Object.hasOwn(host, "performCreateOrUpdate")).toBe(false);
    expect(Object.hasOwn(host, "getHasUnpersistedChanges")).toBe(false);
    expect(Object.hasOwn(host, "requestSubmit")).toBe(false);
    expect(host.performCreateOrUpdate).toBe(PrototypeHost.prototype.performCreateOrUpdate);
    expect(host.getHasUnpersistedChanges()).toBe(false);
  });

  it("uninstall_Twice_Is_Harmless", () => {
    const host = createHost();
    const original = host.performCreateOrUpdate;
    const hook = installSaveHook(host, createEditor(host, { dirty: true }), createCallbacks());

    hook.uninstall();
    hook.uninstall();

    expect(host.performCreateOrUpdate).toBe(original);
  });
  it("uninstall_Does_Not_Remove_A_Newer_Wrapper", async () => {
    const host = createHost();
    const before = {
      performCreateOrUpdate: host.performCreateOrUpdate,
      getHasUnpersistedChanges: host.getHasUnpersistedChanges,
      requestSubmit: host.requestSubmit,
    };
    const editorA = createEditor(host, { dirty: true });
    const editorB = createEditor(host, { dirty: true });
    const callbacksA = createCallbacks();
    const callbacksB = createCallbacks();

    const hookA = installSaveHook(host, editorA, callbacksA);
    const hookB = installSaveHook(host, editorB, callbacksB);
    const wrappersB = {
      performCreateOrUpdate: host.performCreateOrUpdate,
      getHasUnpersistedChanges: host.getHasUnpersistedChanges,
      requestSubmit: host.requestSubmit,
    };

    hookA.uninstall();

    expect(host.performCreateOrUpdate).toBe(wrappersB.performCreateOrUpdate);
    expect(host.getHasUnpersistedChanges).toBe(wrappersB.getHasUnpersistedChanges);
    expect(host.requestSubmit).toBe(wrappersB.requestSubmit);
    // B still works; the retired A wrapper underneath only passes through (A's editor is never saved).
    expect(host.getHasUnpersistedChanges!()).toBe(true);
    await host.requestSubmit!();
    await host.performCreateOrUpdate!();
    expect(editorB.save).toHaveBeenCalledExactlyOnceWith("media-key");
    expect(editorA.save).not.toHaveBeenCalled();
    expect(before.performCreateOrUpdate).toHaveBeenCalledOnce();
    // The fake submit never reaches performCreateOrUpdate: only the live hook's tripwire fires.
    expect(callbacksB.onTripwire).toHaveBeenCalledOnce();
    expect(callbacksA.onTripwire).not.toHaveBeenCalled();

    hookB.uninstall();

    expect(host.performCreateOrUpdate).toBe(before.performCreateOrUpdate);
    expect(host.getHasUnpersistedChanges).toBe(before.getHasUnpersistedChanges);
    expect(host.requestSubmit).toBe(before.requestSubmit);
  });

  it("uninstall_Newest_First_Then_Older_Restores_Originals", () => {
    const host = createHost();
    const original = host.performCreateOrUpdate;
    const hookA = installSaveHook(host, createEditor(host), createCallbacks());
    const wrapperA = host.performCreateOrUpdate;
    const hookB = installSaveHook(host, createEditor(host), createCallbacks());

    hookB.uninstall();
    expect(host.performCreateOrUpdate).toBe(wrapperA);
    hookA.uninstall();
    expect(host.performCreateOrUpdate).toBe(original);
  });

  it("uninstall_Restores_Prototype_Methods_When_Older_Hook_Retired_First", () => {
    class PrototypeHost implements SaveHookHost {
      async performCreateOrUpdate(): Promise<unknown> {
        return undefined;
      }
      getHasUnpersistedChanges(): boolean {
        return false;
      }
      getUnique(): string | undefined {
        return "media-key";
      }
    }
    const host = new PrototypeHost();
    const editorHost = { calls: [] as string[] };
    const hookA = installSaveHook(host, createEditor(editorHost), createCallbacks());
    const hookB = installSaveHook(host, createEditor(editorHost), createCallbacks());

    hookA.uninstall();
    hookB.uninstall();

    expect(Object.hasOwn(host, "performCreateOrUpdate")).toBe(false);
    expect(Object.hasOwn(host, "getHasUnpersistedChanges")).toBe(false);
  });
});

describe("installSaveHook with the load trigger and a real editor", () => {
  it("override_Survives_A_Re_Key_During_Create_And_Is_Saved_Under_The_New_Key", async () => {
    const api = {
      getDefaults: vi.fn(async () => ({ quality: 85, forceWebp: false })),
      getByMediaKey: vi.fn(async (): Promise<StoredOverride | undefined> => undefined),
      create: vi.fn(async (_mediaKey: string, values: { quality: number; forceWebp: boolean }) => ({
        id: "id-1",
        ...values,
      })),
      update: vi.fn(async (id: string, values: { quality: number; forceWebp: boolean }) => ({ id, ...values })),
      remove: vi.fn(async () => undefined),
    };
    const editor = new MediaExceptionEditor(api);
    const loads: Promise<void>[] = [];
    const trigger = createLoadTrigger((unique, isNew) => {
      loads.push(editor.load(unique, isNew));
    });
    let unique = "scaffold-key";
    // Mirrors Umbraco 18.3's performCreateOrUpdate -> #create: the server assigns another key, setUnique()
    // runs while isNew is still true, and only after the persisted data is applied does isNew flip to false.
    const host: SaveHookHost = {
      performCreateOrUpdate: async () => {
        await Promise.resolve();
        unique = "server-key";
        trigger.setUnique(unique);
        await new Promise((resolve) => setTimeout(resolve, 0));
        trigger.setIsNew(false);
      },
      getHasUnpersistedChanges: () => false,
      getUnique: () => unique,
    };
    trigger.setIsNew(true);
    trigger.setUnique(unique);
    await Promise.all(loads);
    editor.setValues({ override: true, quality: 40 });
    const callbacks = createCallbacks();

    installSaveHook(host, editor, callbacks);
    await host.performCreateOrUpdate!();
    await Promise.all(loads);

    expect(callbacks.onSaveFailed).not.toHaveBeenCalled();
    expect(api.create).toHaveBeenCalledExactlyOnceWith("server-key", { quality: 40, forceWebp: false });
    expect(editor.values).toEqual({ override: true, quality: 40, forceWebp: false });
    expect(editor.isDirty).toBe(false);
  });
});
