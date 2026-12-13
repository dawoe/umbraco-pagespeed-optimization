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
});
