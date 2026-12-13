import { describe, expect, it } from "vitest";
import { missingWorkspaceMembers } from "./workspace-guard";

const observable = { subscribe: () => ({ unsubscribe: () => undefined }) };

describe("missingWorkspaceMembers", () => {
  it("complete_Workspace_Has_Nothing_Missing", () => {
    expect(missingWorkspaceMembers({ unique: observable, isNew: observable, getUnique: () => "k" })).toEqual([]);
  });

  it("finds_Members_On_The_Prototype", () => {
    class Workspace {
      unique = observable;
      isNew = observable;
      getUnique() {
        return "k";
      }
    }
    expect(missingWorkspaceMembers(new Workspace())).toEqual([]);
  });

  it("reports_Every_Missing_Member", () => {
    expect(missingWorkspaceMembers({})).toEqual(["unique", "isNew", "getUnique"]);
  });

  it("non_Observable_Or_Non_Function_Counts_As_Missing", () => {
    expect(missingWorkspaceMembers({ unique: "k", isNew: false, getUnique: "k" })).toEqual([
      "unique",
      "isNew",
      "getUnique",
    ]);
  });
});
