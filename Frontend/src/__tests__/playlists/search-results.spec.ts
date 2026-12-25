import { PiniaColada, useQueryCache } from "@pinia/colada";
import { enableAutoUnmount, flushPromises, mount } from "@vue/test-utils";
import { createPinia } from "pinia";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { defineComponent } from "vue";

import PlaylistSearchResults from "@/components/streaming/playlist/PlaylistSearchResults.vue";
import { PLAYLIST_QUERY_KEYS } from "@/queries/playlist";

const { search } = vi.hoisted(() => ({ search: vi.fn() }));

vi.mock("@/api/streaming", () => ({ streamingApi: { getFilesForStreaming: search } }));

enableAutoUnmount(afterEach);

const RowStub = defineComponent({
  props: { file: { required: true, type: Object }, isPlaying: Boolean },
  template: '<li class="row">{{ file.title }}</li>',
});

const PaginationStub = defineComponent({
  emits: ["update:page"],
  props: { page: { required: true, type: Number } },
  template: '<nav :data-page="page" />',
});

const resultPage = (titles: string[], totalCount: number) => ({
  items: titles.map((title) => ({
    fileId: `file-${title}`,
    playlistItemId: `item-${title}`,
    title,
  })),
  totalCount,
  totalPages: Math.ceil(totalCount / 50),
});

const mountResults = async () => {
  const pinia = createPinia();
  const wrapper = mount(PlaylistSearchResults, {
    global: {
      plugins: [pinia, [PiniaColada, { queryOptions: { staleTime: 30_000 } }]],
      stubs: {
        PlaylistSearchResultRow: RowStub,
        Pagination: PaginationStub,
        UPagination: PaginationStub,
      },
    },
    props: { playingIdentity: null, playlistId: "playlist-1", positions: new Map(), query: "love" },
  });
  await flushPromises();

  const goToPage = async (page: number) => {
    wrapper.getComponent(PaginationStub).vm.$emit("update:page", page);
    await flushPromises();
  };
  const titles = () => wrapper.findAll(".row").map((row) => row.text());

  return { goToPage, queryCache: useQueryCache(pinia), titles, wrapper };
};

const requestedPages = () => search.mock.calls.map(([request]) => [request.query, request.page]);

describe("PlaylistSearchResults", () => {
  beforeEach(() => {
    search.mockReset();
  });

  it("shows what the server found in this playlist, in its order", async () => {
    search.mockResolvedValue(resultPage(["b", "a"], 2));

    const { titles } = await mountResults();

    expect(search).toHaveBeenCalledWith(
      expect.objectContaining({ isVideo: false, playlistId: "playlist-1", query: "love" }),
    );
    expect(titles()).toEqual(["b", "a"]);
  });

  it("starts a new search on the first page", async () => {
    search.mockResolvedValue(resultPage(["a"], 60));
    const { goToPage, wrapper } = await mountResults();
    await goToPage(2);

    await wrapper.setProps({ query: "rain" });
    await flushPromises();

    expect(requestedPages()).toEqual([
      ["love", 1],
      ["love", 2],
      ["rain", 1],
    ]);
  });

  it("falls back to the last page left when a playlist change empties the open one", async () => {
    let pages = [resultPage(["first"], 51), resultPage(["last"], 51)];
    search.mockImplementation(({ page }: { page: number }) => Promise.resolve(pages[page - 1]));
    const { goToPage, queryCache, titles } = await mountResults();
    await goToPage(2);
    expect(titles()).toEqual(["last"]);

    pages = [resultPage(["first"], 50), resultPage([], 50)];
    await queryCache.invalidateQueries({ key: PLAYLIST_QUERY_KEYS.detail("playlist-1") });
    await flushPromises();

    expect(titles()).toEqual(["first"]);
  });
});
