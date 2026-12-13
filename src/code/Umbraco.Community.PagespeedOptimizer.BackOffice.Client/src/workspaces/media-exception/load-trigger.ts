/**
 * Decides when the workspace context (re)loads the editor from the host workspace's `unique` and `isNew`
 * observations: once both are known, and again only when the unique changes to a different item.
 * `isNew` turning false after a create keeps the same unique, so it does not reload (the editor already
 * holds the saved state).
 *
 * A unique change while `isNew` has stayed true since a load made with `isNew` true is a re-key, not a
 * different item: Umbraco 18.3's `#create` calls `setUnique(serverKey)` when the server assigned another key,
 * in the middle of the save and before `isNew` flips to false. Reloading then would wipe the override that is
 * about to be saved, so the new unique is adopted without a load. Every real `load()` / `createScaffold()`
 * starts with `resetState()`, which sets `isNew` to undefined; that ends the create and the next unique loads.
 */
export function createLoadTrigger(load: (unique: string, isNew: boolean) => void) {
  let unique: string | null | undefined;
  let isNew: boolean | undefined;
  let loadedUnique: string | undefined;
  // True from a load made with isNew true until isNew is anything other than true.
  let creating = false;

  const check = (): void => {
    if (!unique || isNew === undefined || unique === loadedUnique) return;
    if (creating && isNew) {
      loadedUnique = unique;
      return;
    }
    loadedUnique = unique;
    creating = isNew;
    load(unique, isNew);
  };

  return {
    setUnique(value: string | null | undefined): void {
      unique = value;
      check();
    },
    setIsNew(value: boolean | undefined): void {
      isNew = value;
      if (value !== true) creating = false;
      check();
    },
  };
}
