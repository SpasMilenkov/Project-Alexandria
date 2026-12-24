import { PiniaColada } from "@pinia/colada";
import { flushPromises, shallowMount } from "@vue/test-utils";
import { createPinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { playlistApi } from "@/api/playlist";
import PlaylistDetailsView from "@/views/dashboard/streaming/PlaylistDetailsView.vue";
import PlaylistView from "@/views/dashboard/streaming/PlaylistView.vue";

vi.mock("vue-router", async (original) => ({
  ...(await original<object>()),
  useRoute: () => ({ params: { id: "p1" }, query: {} }),
  useRouter: () => ({ push: vi.fn(), replace: vi.fn() }),
}));

const playlist = { hasCover: true, id: "p1", items: [], name: "Mix" };

const mountView = async (view: typeof PlaylistView | typeof PlaylistDetailsView) => {
  const wrapper = shallowMount(view as typeof PlaylistView, {
    global: { plugins: [createPinia(), PiniaColada] },
  });
  await flushPromises();

  return wrapper.vm as unknown as {
    editTarget?: unknown;
    handleUpdate: (payload: { coverFile?: File; name: string }) => Promise<void>;
  };
};

describe.each([
  ["playlist list", PlaylistView],
  ["playlist page", PlaylistDetailsView],
])("editing from the %s", (_name, view) => {
  beforeEach(() => {
    vi.restoreAllMocks();
    vi.spyOn(playlistApi, "getAll").mockResolvedValue({ items: [playlist] } as never);
    vi.spyOn(playlistApi, "getById").mockResolvedValue(playlist as never);
    vi.spyOn(playlistApi, "uploadPlaylistCover").mockResolvedValue(undefined as never);
  });

  it("leaves the cover alone unless a new one was picked", async () => {
    const update = vi.spyOn(playlistApi, "update").mockResolvedValue(playlist as never);
    const vm = await mountView(view);

    if (view === PlaylistView) vm.editTarget = playlist;
    await vm.handleUpdate({ name: "Renamed" });

    expect(update).toHaveBeenCalledTimes(1);
    expect(update.mock.calls[0]?.[1].hasCover).toBeUndefined();

    if (view === PlaylistView) vm.editTarget = playlist;
    await vm.handleUpdate({ coverFile: new File(["x"], "cover.png"), name: "Renamed" });

    expect(update.mock.lastCall?.[1].hasCover).toBe(true);
  });
});
