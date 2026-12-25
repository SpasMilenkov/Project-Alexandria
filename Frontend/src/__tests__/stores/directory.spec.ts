import { createPinia, setActivePinia } from "pinia";
import { beforeEach, describe, expect, it } from "vitest";

import { useDirectoryStore } from "@/stores/directory";

describe("useDirectoryStore", () => {
  beforeEach(() => {
    setActivePinia(createPinia());
  });

  it("starts with default values", () => {
    const store = useDirectoryStore();
    expect(store.selectedDirectories).toHaveLength(0);
    expect(store.modificationOriginDirId).toBeNull();
  });

  it("forgets the clipboard when the session ends", () => {
    const store = useDirectoryStore();
    store.selectedDirectories = ["d1"];
    store.modificationOriginDirId = "origin";
    store.resetSessionState();
    expect(store.selectedDirectories).toHaveLength(0);
    expect(store.modificationOriginDirId).toBeNull();
  });
});
