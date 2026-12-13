import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { createSaveHookCallbacks, SAVE_FAILED_MESSAGE, TRIPWIRE_MESSAGE } from "./save-hook-callbacks";

function createTarget() {
  return { notifyError: vi.fn<(message: string) => void>(), enableFallbackSave: vi.fn<() => void>() };
}

describe("createSaveHookCallbacks", () => {
  beforeEach(() => {
    vi.spyOn(console, "error").mockImplementation(() => undefined);
    vi.spyOn(console, "warn").mockImplementation(() => undefined);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it("save_Failed_Notifies_Every_Time", () => {
    const target = createTarget();
    const callbacks = createSaveHookCallbacks(target);

    callbacks.onSaveFailed(new Error("a"));
    callbacks.onSaveFailed(new Error("b"));

    expect(target.notifyError.mock.calls).toEqual([[SAVE_FAILED_MESSAGE], [SAVE_FAILED_MESSAGE]]);
    expect(target.enableFallbackSave).not.toHaveBeenCalled();
  });

  it("tripwire_Enables_Fallback_And_Notifies_Once", () => {
    const target = createTarget();
    const callbacks = createSaveHookCallbacks(target);

    callbacks.onTripwire();
    callbacks.onTripwire();

    expect(target.enableFallbackSave).toHaveBeenCalledOnce();
    expect(target.notifyError).toHaveBeenCalledExactlyOnceWith(TRIPWIRE_MESSAGE);
  });

  it("callbacks_Never_Throw", () => {
    const target = {
      notifyError: vi.fn(() => {
        throw new Error("no notifications");
      }),
      enableFallbackSave: vi.fn(() => {
        throw new Error("no state");
      }),
    };
    const callbacks = createSaveHookCallbacks(target);

    expect(() => callbacks.onSaveFailed(new Error("x"))).not.toThrow();
    expect(() => callbacks.onTripwire()).not.toThrow();
    expect(target.notifyError).toHaveBeenCalledTimes(2);
  });
});
