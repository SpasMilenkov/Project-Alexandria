import { createPinia, setActivePinia } from "pinia";
import { beforeEach, describe, expect, it } from "vitest";

import { useFileStore } from "@/stores/file";

describe("useFileStore", () => {
  beforeEach(() => {
    setActivePinia(createPinia());
  });

  it("starts with default values", () => {
    const store = useFileStore();
    expect(store.selectedFiles).toHaveLength(0);
    expect(store.modificationOriginDirId).toBeNull();
    expect(store.copyMode).toBe(true);
  });

  it("shares copy mode across usages so cross-tab cuts still move", () => {
    const firstTab = useFileStore();
    const secondTab = useFileStore();
    firstTab.copyMode = false;
    expect(secondTab.copyMode).toBe(false);
    secondTab.copyMode = true;
    expect(firstTab.copyMode).toBe(true);
  });
});
