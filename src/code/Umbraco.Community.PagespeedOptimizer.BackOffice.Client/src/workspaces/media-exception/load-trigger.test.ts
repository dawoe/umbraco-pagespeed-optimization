import { describe, expect, it, vi } from "vitest";
import { createLoadTrigger } from "./load-trigger";

describe("createLoadTrigger", () => {
  it("waits_Until_Unique_And_IsNew_Are_Known", () => {
    const load = vi.fn();
    const trigger = createLoadTrigger(load);

    trigger.setUnique("a");
    expect(load).not.toHaveBeenCalled();
    trigger.setIsNew(false);

    expect(load).toHaveBeenCalledExactlyOnceWith("a", false);
  });

  it("isNew_First_Then_Unique_Loads_Once", () => {
    const load = vi.fn();
    const trigger = createLoadTrigger(load);

    trigger.setIsNew(true);
    trigger.setUnique(null);
    trigger.setUnique("new-key");

    expect(load).toHaveBeenCalledExactlyOnceWith("new-key", true);
  });

  it("same_Unique_Does_Not_Reload_When_IsNew_Flips_After_Create", () => {
    const load = vi.fn();
    const trigger = createLoadTrigger(load);

    trigger.setIsNew(true);
    trigger.setUnique("key");
    trigger.setIsNew(false);
    trigger.setUnique("key");

    expect(load).toHaveBeenCalledExactlyOnceWith("key", true);
  });

  it("different_Unique_Reloads", () => {
    const load = vi.fn();
    const trigger = createLoadTrigger(load);

    trigger.setIsNew(false);
    trigger.setUnique("a");
    trigger.setUnique("b");

    expect(load.mock.calls).toEqual([
      ["a", false],
      ["b", false],
    ]);
  });

  it("returning_To_A_Previous_Unique_Reloads", () => {
    const load = vi.fn();
    const trigger = createLoadTrigger(load);

    trigger.setIsNew(false);
    trigger.setUnique("a");
    trigger.setUnique("b");
    trigger.setUnique("a");

    expect(load).toHaveBeenCalledTimes(3);
  });

  it("cleared_Unique_Does_Not_Load", () => {
    const load = vi.fn();
    const trigger = createLoadTrigger(load);

    trigger.setIsNew(false);
    trigger.setUnique("a");
    trigger.setUnique(undefined);
    trigger.setUnique(null);

    expect(load).toHaveBeenCalledOnce();
  });
  // Umbraco 18.3's #create calls setUnique(serverKey) while isNew is still true; only afterwards does isNew flip.
  it("re_Key_During_Create_Does_Not_Reload", () => {
    const load = vi.fn();
    const trigger = createLoadTrigger(load);

    trigger.setIsNew(true);
    trigger.setUnique("scaffold-key");
    trigger.setUnique("server-key");
    trigger.setIsNew(false);

    expect(load).toHaveBeenCalledExactlyOnceWith("scaffold-key", true);
  });

  it("load_After_Re_Key_Reloads_When_IsNew_Passes_Through_Undefined", () => {
    const load = vi.fn();
    const trigger = createLoadTrigger(load);

    trigger.setIsNew(true);
    trigger.setUnique("scaffold-key");
    trigger.setUnique("server-key");
    trigger.setIsNew(false);
    // A real load(): resetState() sets isNew to undefined, then isNew false, then the unique.
    trigger.setIsNew(undefined);
    trigger.setIsNew(false);
    trigger.setUnique("other-key");

    expect(load.mock.calls).toEqual([
      ["scaffold-key", true],
      ["other-key", false],
    ]);
  });

  it("new_Scaffold_After_A_Scaffold_Reloads", () => {
    const load = vi.fn();
    const trigger = createLoadTrigger(load);

    trigger.setIsNew(true);
    trigger.setUnique("scaffold-1");
    // createScaffold(): resetState() sets isNew to undefined, then isNew true, then the new unique.
    trigger.setIsNew(undefined);
    trigger.setIsNew(true);
    trigger.setUnique("scaffold-2");

    expect(load.mock.calls).toEqual([
      ["scaffold-1", true],
      ["scaffold-2", true],
    ]);
  });

  it("scaffold_After_An_Existing_Item_Loads_The_Scaffold", () => {
    const load = vi.fn();
    const trigger = createLoadTrigger(load);

    trigger.setIsNew(false);
    trigger.setUnique("existing-key");
    trigger.setIsNew(undefined);
    trigger.setIsNew(true);
    trigger.setUnique("scaffold-key");

    expect(load.mock.calls).toEqual([
      ["existing-key", false],
      ["scaffold-key", true],
    ]);
  });

  it("unique_Change_After_Create_Finished_Reloads", () => {
    const load = vi.fn();
    const trigger = createLoadTrigger(load);

    trigger.setIsNew(true);
    trigger.setUnique("key");
    trigger.setIsNew(false);
    trigger.setUnique("other-key");

    expect(load.mock.calls).toEqual([
      ["key", true],
      ["other-key", false],
    ]);
  });
});
