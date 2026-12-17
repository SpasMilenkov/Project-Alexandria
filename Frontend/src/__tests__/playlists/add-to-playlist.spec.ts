import { enableAutoUnmount, flushPromises, mount } from "@vue/test-utils";
import { createPinia } from "pinia";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ref } from "vue";

import AddToPlaylistModal from "@/components/streaming/playlist/AddToPlaylistModal.vue";
import { describeAddedSongs } from "@/features/playlists/add-songs";

const mocks = vi.hoisted(() => ({
  addSongs: vi.fn(),
  create: vi.fn(),
  toast: { error: vi.fn(), success: vi.fn(), warning: vi.fn() },
}));

vi.mock("@/mutations/playlists", () => ({
  addPlaylistSongs: () => ({ isLoading: ref(false), mutateAsync: mocks.addSongs }),
  createPlaylist: () => ({ isLoading: ref(false), mutateAsync: mocks.create }),
}));
vi.mock("@/queries/playlist", () => ({ getPlaylists: vi.fn() }));
vi.mock("@pinia/colada", () => ({
  useQuery: () => ({
    data: ref({ items: [{ id: "p1", itemCount: 4, name: "Road trip" }], totalCount: 1 }),
    error: ref<unknown>(null),
    isPending: ref(false),
  }),
}));
vi.mock("vue-router", () => ({ useRouter: () => ({ push: vi.fn() }) }));
vi.mock("@/composables/useAppToast", () => ({ useAppToast: () => mocks.toast }));

enableAutoUnmount(afterEach);

const selection = { directoryIds: ["d1"], fileIds: ["f1"] };
const modalStub = { template: '<div><slot name="body" /></div>' };

const mountModal = () =>
  mount(AddToPlaylistModal, {
    global: {
      plugins: [createPinia()],
      stubs: { HomeCollectionCover: true, Modal: modalStub, UModal: modalStub },
    },
    props: { selection, selectionLabel: "1 file and 1 folder", suggestedName: "Rock" },
  });

describe("AddToPlaylistModal", () => {
  beforeEach(() => vi.clearAllMocks());

  it("creates a playlist from the selection under the suggested name", async () => {
    mocks.create.mockResolvedValue({
      coverError: null,
      notReadyCount: 3,
      playlist: { id: "p2", itemCount: 12, name: "Rock" },
    });
    const wrapper = mountModal();

    await wrapper.get("form").trigger("submit");
    await flushPromises();

    expect(mocks.create).toHaveBeenCalledWith(
      expect.objectContaining({ req: expect.objectContaining({ name: "Rock", ...selection }) }),
    );
    expect(mocks.toast.success).toHaveBeenCalledWith(
      'Added 12 songs to "Rock"',
      expect.objectContaining({ description: "3 songs aren't ready to stream yet." }),
    );
    expect(wrapper.emitted("close")).toEqual([[true]]);
  });

  it("says so when the playlist was created without its cover", async () => {
    mocks.create.mockResolvedValue({
      coverError: new Error("upload failed"),
      notReadyCount: 0,
      playlist: { id: "p2", itemCount: 12, name: "Rock" },
    });
    const wrapper = mountModal();

    await wrapper.get("form").trigger("submit");
    await flushPromises();

    expect(mocks.toast.warning).toHaveBeenCalledWith(
      'Added 12 songs to "Rock"',
      expect.objectContaining({
        description: "The cover image didn't upload. Edit the playlist to try again.",
      }),
    );
    expect(wrapper.emitted("close")).toEqual([[true]]);
  });

  it("adds the selection to the clicked playlist", async () => {
    mocks.addSongs.mockResolvedValue({
      addedCount: 2,
      alreadyInPlaylistCount: 0,
      notReadyCount: 0,
    });
    const wrapper = mountModal();

    await wrapper.get("li button").trigger("click");
    await flushPromises();

    expect(mocks.addSongs).toHaveBeenCalledWith({ playlistId: "p1", req: selection });
    expect(wrapper.emitted("close")).toEqual([[true]]);
  });

  it("stays open when the server refuses the selection", async () => {
    mocks.addSongs.mockRejectedValue(new Error("refused"));
    const wrapper = mountModal();

    await wrapper.get("li button").trigger("click");
    await flushPromises();

    expect(mocks.toast.error).toHaveBeenCalledTimes(1);
    expect(wrapper.emitted("close")).toBeUndefined();
  });
});

describe("describeAddedSongs", () => {
  it("says why songs were left out", () => {
    const result = { addedCount: 0, alreadyInPlaylistCount: 2, notReadyCount: 1 };

    expect(describeAddedSongs(result, "Mix")).toEqual({
      description: "2 songs were already there. 1 song isn't ready to stream yet.",
      title: 'Nothing new to add to "Mix"',
    });
  });
});
