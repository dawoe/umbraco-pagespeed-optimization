/** Members of the media workspace context the context reads besides the save hook's methods. */
const REQUIRED_MEMBERS = ["unique", "isNew", "getUnique"] as const;

function isObservable(value: unknown): boolean {
  return typeof value === "object" && value !== null && typeof (value as { subscribe?: unknown }).subscribe === "function";
}

/**
 * Returns the names of the members the media workspace context lacks: `unique` and `isNew` must be
 * observables, `getUnique` a function. Empty when the context can be used. (The save hook guards
 * `performCreateOrUpdate` / `getHasUnpersistedChanges` itself.)
 */
export function missingWorkspaceMembers(workspace: object): string[] {
  const candidate = workspace as Record<(typeof REQUIRED_MEMBERS)[number], unknown>;
  return REQUIRED_MEMBERS.filter((name) =>
    name === "getUnique" ? typeof candidate[name] !== "function" : !isObservable(candidate[name]),
  );
}
