import { PiniaColada } from "@pinia/colada";
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { directoryApi } from "@/api/directory";
import { useParentDirectoryPicker } from "@/composables/useParentDirectoryPicker";

const toastError = vi.fn();
vi.mock("@/composables/useAppToast", () => ({
  useAppToast: () => ({ error: toastError }),
}));

vi.mock("@/api/directory", () => ({
  directoryApi: { searchDirectory: vi.fn() },
}));

const search = vi.mocked(directoryApi.searchDirectory);

const mountPicker = () => {
  const wrapper = mount(
    { render: () => null, setup: () => ({ picker: useParentDirectoryPicker("d0", "Current") }) },
    { global: { plugins: [createPinia(), PiniaColada] } },
  );

  return wrapper.vm.picker;
};

describe("useParentDirectoryPicker", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it("adds the found folders after the current one", async () => {
    search.mockResolvedValueOnce({ items: [{ id: "d1", name: "Photos" }] } as never);
    const picker = mountPicker();

    await picker.searchParentDirectory("pho");

    expect(picker.parentDirectoryOptions.value).toEqual([
      { id: "d0", label: "Current" },
      { id: "d1", label: "Photos" },
    ]);
    expect(toastError).not.toHaveBeenCalled();
  });

  it("reports a failed search and stops loading", async () => {
    const failure = new Error("offline");
    search.mockRejectedValueOnce(failure);
    const picker = mountPicker();

    await picker.searchParentDirectory("pho");
    await flushPromises();

    expect(toastError).toHaveBeenCalledWith("Couldn't search folders", failure);
    expect(picker.isLoadingParentDirs.value).toBe(false);
    expect(picker.parentDirectoryOptions.value).toEqual([{ id: "d0", label: "Current" }]);
  });
});
