import { PiniaColada, useQueryCache } from "@pinia/colada";
import { flushPromises, shallowMount } from "@vue/test-utils";
import { createPinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { createApp, defineComponent } from "vue";

import type { PlaylistItemResponse } from "@/api/playlist";

import { directoryApi } from "@/api/directory";
import { ApiError } from "@/api/errors";
import { fileApi } from "@/api/file";
import { playlistApi } from "@/api/playlist";
import { streamingApi } from "@/api/streaming";
import PlaylistItemRow from "@/components/streaming/playlist/PlaylistItemRow.vue";
import PlaylistSearchResults from "@/components/streaming/playlist/PlaylistSearchResults.vue";
import { restoreFromAudit } from "@/mutations/activity";
import { deleteDirectory, restoreDirectories } from "@/mutations/directories";
import { deleteFiles, deleteVersion, restoreFileVersion, restoreFiles } from "@/mutations/files";
import { PLAYLIST_QUERY_KEYS } from "@/queries/playlist";
import PlaylistDetailsView from "@/views/dashboard/streaming/PlaylistDetailsView.vue";

const { toast } = vi.hoisted(() => ({ toast: { error: vi.fn(), warning: vi.fn() } }));

vi.mock("@/composables/useAppToast", () => ({ useAppToast: () => toast }));

vi.mock("vue-router", async (original) => ({
  ...(await original<object>()),
  useRoute: () => ({ params: { id: "p1" }, query: {} }),
  useRouter: () => ({ back: vi.fn(), push: vi.fn(), replace: vi.fn() }),
}));

const track = (id: string, isInTrash: boolean): PlaylistItemResponse => ({
  album: null,
  artist: null,
  createdAt: "2026-12-01T00:00:00Z",
  duration: 120,
  fileId: `file-${id}`,
  fileName: `${id}.mp3`,
  id,
  isInTrash,
  mimeType: "audio/mpeg",
  position: 0,
  representations: [],
  title: null,
  transpilationJobId: `job-${id}`,
});

const mountRow = (isInTrash: boolean) =>
  shallowMount(PlaylistItemRow, {
    global: { plugins: [createPinia()], renderStubDefaultSlot: true },
    props: { draggedItemId: null, item: track("a", isInTrash) },
  });

const mountPage = async (items: PlaylistItemResponse[]) => {
  const getById = vi.spyOn(playlistApi, "getById").mockResolvedValue(playlistWith(items));
  const pinia = createPinia();
  const wrapper = shallowMount(PlaylistDetailsView, {
    global: { plugins: [pinia, PiniaColada] },
  });
  await flushPromises();

  return {
    getById,
    pinia,
    vm: wrapper.vm as unknown as {
      hasPlayableItems: boolean;
      playFromItem: (itemId: string, fileId: string) => Promise<void>;
    },
  };
};

const playlistWith = (items: PlaylistItemResponse[]) =>
  ({ hasCover: false, id: "p1", items, name: "Mix" }) as never;

const refusePlayback = () =>
  vi
    .spyOn(streamingApi, "getFilesForStreaming")
    .mockRejectedValue(new ApiError("Not found", { kind: "http", status: 404 }));

beforeEach(() => {
  vi.restoreAllMocks();
  toast.error.mockReset();
  toast.warning.mockReset();
});

describe("playlist songs in the trash", () => {
  it("only plays a row whose file is not in the trash", async () => {
    const trashed = mountRow(true);
    await trashed.trigger("click");

    expect(trashed.emitted("play")).toBeUndefined();
    expect(trashed.find("button").exists()).toBe(false);
    expect(trashed.html()).toContain("In trash");

    const playable = mountRow(false);
    await playable.trigger("click");

    expect(playable.emitted("play")).toHaveLength(1);
    expect(playable.html()).not.toContain("In trash");
  });

  it("has nothing to play when every song is in the trash", async () => {
    const mixed = await mountPage([track("a", true), track("b", false)]);
    expect(mixed.vm.hasPlayableItems).toBe(true);

    const trashedOnly = await mountPage([track("a", true)]);
    expect(trashedOnly.vm.hasPlayableItems).toBe(false);
  });

  it.each([
    ["was removed", [], "That track is no longer in this playlist"],
    ["is in the trash", [track("a", true)], "That track is in the trash"],
    ["is still listed", [track("a", false)], "That track can't be played right now"],
  ])("explains why a song that %s can't be played", async (_, refreshed, title) => {
    const { getById, vm } = await mountPage([track("a", false)]);
    refusePlayback();
    getById.mockResolvedValue(playlistWith(refreshed));

    await vm.playFromItem("a", "file-a");

    expect(getById).toHaveBeenCalledTimes(2);
    expect(toast.warning.mock.calls.map(([shown]) => shown)).toEqual([title]);
    expect(toast.error).not.toHaveBeenCalled();
  });

  it("says so when the playlist can't be refreshed", async () => {
    const { getById, vm } = await mountPage([track("a", false)]);
    refusePlayback();
    getById.mockRejectedValue(new ApiError("Down", { kind: "network" }));

    await vm.playFromItem("a", "file-a");

    expect(toast.warning).not.toHaveBeenCalled();
    expect(toast.error).toHaveBeenCalledOnce();
  });

  it("refreshes the search inside the playlist too", async () => {
    const { pinia, vm } = await mountPage([track("a", false)]);
    const request = refusePlayback().mockResolvedValueOnce({
      items: [],
      totalCount: 0,
      totalPages: 0,
    } as never);
    shallowMount(PlaylistSearchResults, {
      global: { plugins: [pinia, PiniaColada] },
      props: { playingIdentity: null, playlistId: "p1", positions: new Map(), query: "love" },
    });
    await flushPromises();
    const searches = () => request.mock.calls.filter(([{ query }]) => query === "love");
    expect(searches()).toHaveLength(1);

    await vm.playFromItem("a", "file-a");

    expect(searches()).toHaveLength(2);
  });

  it("refreshes open playlists after files are trashed or restored", async () => {
    vi.spyOn(fileApi, "deleteFiles").mockResolvedValue(undefined);
    vi.spyOn(fileApi, "restoreFiles").mockResolvedValue(1);
    vi.spyOn(fileApi, "deleteFileVersion").mockResolvedValue(undefined as never);
    vi.spyOn(fileApi, "restoreVersion").mockResolvedValue(undefined as never);
    vi.spyOn(directoryApi, "deleteDirectory").mockResolvedValue(undefined);
    vi.spyOn(directoryApi, "restoreDirectories").mockResolvedValue(undefined as never);

    const app = createApp(defineComponent({ render: () => null }));
    app.use(createPinia());
    app.use(PiniaColada);
    const invalidate = vi
      .spyOn(
        app.runWithContext(() => useQueryCache()),
        "invalidateQueries",
      )
      .mockImplementation(() => undefined as never);
    const mutations = app.runWithContext(() => ({
      deleteDirectory: deleteDirectory(),
      deleteFiles: deleteFiles(),
      deleteVersion: deleteVersion(),
      restoreDirectories: restoreDirectories(),
      restoreFiles: restoreFiles(),
      restoreFileVersion: restoreFileVersion(),
      restoreFromAudit: restoreFromAudit(),
    }));

    const runs = [
      () => mutations.deleteFiles.mutateAsync({ ids: ["f1"] }),
      () => mutations.restoreFiles.mutateAsync(["f1"]),
      () => mutations.deleteVersion.mutateAsync({ fileId: "f1", versionId: "v1" }),
      () => mutations.restoreFileVersion.mutateAsync({ fileId: "f1", versionId: "v1" }),
      () =>
        mutations.deleteDirectory.mutateAsync({
          id: "d1",
          options: { force: true },
          originId: null,
        }),
      () => mutations.restoreDirectories.mutateAsync(["d1"]),
      () => mutations.restoreFromAudit.mutateAsync({ fileId: "f1", kind: "file" }),
    ];

    for (const run of runs) {
      invalidate.mockClear();
      // oxlint-disable-next-line no-await-in-loop
      await run();
      expect(invalidate).toHaveBeenCalledWith({ key: [...PLAYLIST_QUERY_KEYS.root, "detail"] });
    }

    app.unmount();
  });
});
