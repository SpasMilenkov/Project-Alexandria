import { PiniaColada } from "@pinia/colada";
import { flushPromises, shallowMount } from "@vue/test-utils";
import { createPinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { createRouter, createWebHistory } from "vue-router";

import PlaylistView from "@/views/dashboard/streaming/PlaylistView.vue";

const { mockGetAll } = vi.hoisted(() => ({ mockGetAll: vi.fn() }));

vi.mock("@/api/playlist", () => ({ playlistApi: { getAll: mockGetAll } }));

vi.mock("@/stores/stream-player", () => ({
  usePlayerStore: () => ({ context: null, isPlaying: false }),
}));

vi.mock("@/composables/useAppToast", () => ({ useAppToast: () => ({}) }));

// Mounts on whatever history entry the browser is on, like a reload does.
const mountCurrentEntry = async () => {
  const router = createRouter({
    history: createWebHistory(),
    routes: [{ path: "/streaming/playlists", component: PlaylistView }],
  });
  await router.push(window.location.pathname + window.location.search);

  const wrapper = shallowMount(PlaylistView, {
    global: {
      // Nothing stays fresh, so every state change shows up as a request.
      plugins: [router, createPinia(), [PiniaColada, { queryOptions: { staleTime: 0 } }]],
      stubs: { Button: { template: "<button />" } },
    },
  });
  await flushPromises();

  return { router, wrapper };
};

const openLink = (url: string) => {
  window.history.pushState(null, "", url);
  return mountCurrentEntry();
};

const lastRequest = () => {
  const [page, pageSize, filters] = mockGetAll.mock.lastCall!;
  return { page, pageSize, starredFirst: filters.starredFirst };
};

describe("playlist browse navigation", () => {
  beforeEach(() => {
    localStorage.clear();
    mockGetAll.mockReset();
    mockGetAll.mockResolvedValue({
      items: [],
      currentPage: 1,
      pageSize: 15,
      totalCount: 90,
      totalPages: 6,
    });
  });

  it("returns to page one when favorites first or the page size changes", async () => {
    const { router, wrapper } = await openLink("/streaming/playlists?page=3");

    await wrapper.find('[aria-label="Favorites first"]').trigger("click");
    await flushPromises();
    expect(router.currentRoute.value.query).toEqual({ favoritesFirst: "1" });
    expect(lastRequest()).toEqual({ page: 1, pageSize: 15, starredFirst: true });

    await router.replace("/streaming/playlists?favoritesFirst=1&page=3");
    await flushPromises();
    wrapper.findComponent('[aria-label="Playlists per page"]').vm.$emit("update:modelValue", 30);
    await flushPromises();
    expect(router.currentRoute.value.query).toEqual({ favoritesFirst: "1", pageSize: "30" });
    expect(lastRequest()).toEqual({ page: 1, pageSize: 30, starredFirst: true });

    wrapper.unmount();
  });

  it("restores the page along with the other state when going back", async () => {
    const { router, wrapper } = await openLink(
      "/streaming/playlists?page=2&pageSize=30&favoritesFirst=1&origin=auto",
    );
    expect(lastRequest()).toEqual({ page: 2, pageSize: 30, starredFirst: true });

    await router.push("/streaming/playlists");
    await flushPromises();
    expect(lastRequest()).toEqual({ page: 1, pageSize: 15, starredFirst: false });

    router.back();
    await vi.waitFor(() =>
      expect(router.currentRoute.value.query).toEqual({
        page: "2",
        pageSize: "30",
        favoritesFirst: "1",
        origin: "auto",
      }),
    );
    await flushPromises();
    expect(lastRequest()).toEqual({ page: 2, pageSize: 30, starredFirst: true });

    wrapper.unmount();
  });

  it("remembers what was changed on the page, not what a link brought along", async () => {
    const first = await openLink("/streaming/playlists");
    await first.wrapper.find('[label="Manual"]').trigger("click");
    await first.wrapper.find('[aria-label="Favorites first"]').trigger("click");
    await flushPromises();
    first.wrapper.unmount();

    const linked = await openLink("/streaming/playlists?origin=auto");
    expect(linked.router.currentRoute.value.query).toEqual({ origin: "auto", favoritesFirst: "1" });
    linked.wrapper.findComponent('[aria-label="Playlist pages"]').vm.$emit("update:page", 2);
    await flushPromises();
    expect(lastRequest()).toEqual({ page: 2, pageSize: 15, starredFirst: true });
    linked.wrapper.unmount();

    const { router, wrapper } = await openLink("/streaming/playlists");
    expect(router.currentRoute.value.query).toEqual({ origin: "manual", favoritesFirst: "1" });
    expect(lastRequest()).toEqual({ page: 1, pageSize: 15, starredFirst: true });

    wrapper.unmount();
  });

  it("goes back to the unfiltered list even when filters were remembered since", async () => {
    const unfiltered = await openLink("/streaming/playlists");
    unfiltered.wrapper.unmount();

    const later = await openLink("/streaming/playlists");
    await later.wrapper.find('[aria-label="Favorites first"]').trigger("click");
    await flushPromises();
    later.wrapper.unmount();

    window.history.back();
    await vi.waitFor(() => expect(window.location.search).toBe(""));

    const { router, wrapper } = await mountCurrentEntry();
    expect(router.currentRoute.value.query).toEqual({});
    expect(lastRequest()).toEqual({ page: 1, pageSize: 15, starredFirst: false });

    wrapper.unmount();
  });

  it("does not bring back filters that were turned off", async () => {
    const first = await openLink("/streaming/playlists");
    const toggle = first.wrapper.find('[aria-label="Favorites first"]');
    await toggle.trigger("click");
    await flushPromises();
    await toggle.trigger("click");
    await flushPromises();
    expect(first.router.currentRoute.value.query).toEqual({});
    first.wrapper.unmount();

    const { router, wrapper } = await openLink("/streaming/playlists");
    expect(router.currentRoute.value.query).toEqual({});
    expect(lastRequest()).toEqual({ page: 1, pageSize: 15, starredFirst: false });

    wrapper.unmount();
  });
});
