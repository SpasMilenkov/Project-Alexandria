import { PiniaColada } from "@pinia/colada";
import { flushPromises, shallowMount } from "@vue/test-utils";
import { createPinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { directoryApi } from "@/api/directory";
import { fileApi } from "@/api/file";
import FileExplorerTab from "@/components/dashboard/file-system/FileExplorerTab.vue";
import FolderDetailsDrawer from "@/components/dashboard/file-system/FolderDetailsDrawer.vue";

const { downloadBulk, openModal } = vi.hoisted(() => ({
  downloadBulk: vi.fn(),
  openModal: vi.fn(),
}));

vi.mock("vue-router", async (original) => ({
  ...(await original<object>()),
  useRoute: () => ({ params: {}, query: {} }),
  useRouter: () => ({ push: vi.fn(), replace: vi.fn() }),
}));

vi.mock("@/composables/useFileDownload", () => ({
  useFileDownload: () => ({ downloadBulk, downloadFile: vi.fn(), downloadVersion: vi.fn() }),
}));

vi.mock("@/composables/useLazyOverlay", () => ({
  useLazyModal: () => ({ closeOwned: vi.fn(), isScopeDisposed: () => false, open: openModal }),
}));

const emptyPage = {
  currentPage: 1,
  hasNext: false,
  hasPrevious: false,
  items: [],
  pageSize: 50,
  totalCount: 0,
  totalPages: 0,
};

const mountExplorer = async () => {
  const wrapper = shallowMount(FileExplorerTab, {
    global: { plugins: [createPinia(), PiniaColada] },
    props: { tabId: "tab" },
  });
  await flushPromises();

  // Another file is selected, so an action that falls back to the selection hits the wrong item.
  (wrapper.vm as unknown as { selectedFiles: Set<string> }).selectedFiles = new Set(["f1"]);

  return { drawer: wrapper.getComponent(FolderDetailsDrawer), wrapper };
};

describe("folder drawer actions in the explorer", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    downloadBulk.mockReset();
    openModal.mockReset().mockReturnValue({ result: Promise.resolve(undefined) });
    vi.spyOn(directoryApi, "getRooSubDirectories").mockResolvedValue(emptyPage as never);
    vi.spyOn(fileApi, "getRootFiles").mockResolvedValue(emptyPage as never);
  });

  it("deletes the drawer's folder and leaves the selected file alone", async () => {
    const deleteDirectory = vi.spyOn(directoryApi, "deleteDirectory").mockResolvedValue();
    const deleteFiles = vi.spyOn(fileApi, "deleteFiles").mockResolvedValue();
    const { drawer, wrapper } = await mountExplorer();

    drawer.vm.$emit("delete", ["d1"]);
    await flushPromises();

    expect(deleteDirectory).toHaveBeenCalledWith("d1", { force: false });
    expect(deleteFiles).not.toHaveBeenCalled();
    wrapper.unmount();
  });

  it("moves and downloads the drawer's folder, not the selection", async () => {
    const { drawer, wrapper } = await mountExplorer();

    drawer.vm.$emit("move", "d1");
    drawer.vm.$emit("download", ["d1"]);
    await flushPromises();

    expect(openModal).toHaveBeenCalledWith(
      expect.objectContaining({ directories: ["d1"], files: [], mode: "move" }),
    );
    expect(downloadBulk).toHaveBeenCalledWith([], ["d1"]);
    wrapper.unmount();
  });
});
