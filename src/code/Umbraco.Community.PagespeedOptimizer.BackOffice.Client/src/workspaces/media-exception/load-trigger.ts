/**
 * Decides when the workspace context (re)loads the editor from the host workspace's `unique` and `isNew`
 * observations: once both are known, and again only when the unique changes to a different item.
 * `isNew` turning false after a create keeps the same unique, so it does not reload (the editor already
 * holds the saved state).
 */
export function createLoadTrigger(load: (unique: string, isNew: boolean) => void) {
  let unique: string | null | undefined;
  let isNew: boolean | undefined;
  let loadedUnique: string | undefined;

  const check = (): void => {
    if (!unique || isNew === undefined || unique === loadedUnique) return;
    loadedUnique = unique;
    load(unique, isNew);
  };

  return {
    setUnique(value: string | null | undefined): void {
      unique = value;
      check();
    },
    setIsNew(value: boolean | undefined): void {
      isNew = value;
      check();
    },
  };
}
