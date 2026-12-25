import { PiniaColada, useQueryCache } from "@pinia/colada";
import { flushPromises, shallowMount } from "@vue/test-utils";
import { createPinia } from "pinia";
import { afterEach, describe, expect, it, vi } from "vitest";

import { streamingApi } from "@/api/streaming";
import BlockSpinner from "@/components/common/BlockSpinner.vue";
import { STREAMING_QUERY_KEYS } from "@/queries/streaming";
import StreamHistoryView from "@/views/dashboard/streaming/StreamHistoryView.vue";

const page = (titles: string[]) =>
  ({
    items: titles.map((title) => ({
      id: title,
      lastAccessedAt: "2026-12-24T10:00:00Z",
      positionSeconds: 30,
      qualifiedPlayCount: 1,
      title,
      totalListenedSeconds: 30,
    })),
    totalCount: titles.length,
    totalPages: 1,
  }) as never;

const mountPage = async (titles: string[]) => {
  const api = vi.spyOn(streamingApi, "getHistory").mockResolvedValue(page(titles));
  const pinia = createPinia();
  const wrapper = shallowMount(StreamHistoryView, {
    global: {
      plugins: [pinia, PiniaColada],
      stubs: {
        Button: { template: "<button><slot /></button>" },
        Collapsible: { template: "<section><slot /></section>" },
        EmptyStatePanel: { template: "<div><slot /></div>" },
      },
    },
  });
  await flushPromises();

  const refresh = () =>
    useQueryCache(pinia).invalidateQueries({ key: [...STREAMING_QUERY_KEYS.root, "history"] });
  const hasSpinner = () => wrapper.findComponent(BlockSpinner).exists();

  return { api, hasSpinner, refresh, wrapper };
};

describe("Stream history refresh", () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it("keeps the rows during a background refresh, also when it fails", async () => {
    const { api, hasSpinner, refresh, wrapper } = await mountPage(["Song"]);

    const { promise, reject } = Promise.withResolvers<never>();
    api.mockReturnValue(promise);
    const refreshed = refresh();
    await flushPromises();
    expect(api).toHaveBeenCalledTimes(2);
    expect(wrapper.text()).toContain("Song");
    expect(hasSpinner()).toBe(false);

    reject(new Error("offline"));
    await refreshed.catch(() => {});
    await flushPromises();
    expect(wrapper.text()).toContain("Song");
    wrapper.unmount();
  });

  it("shows the spinner when leaving an empty filter", async () => {
    const { api, hasSpinner, wrapper } = await mountPage([]);
    expect(hasSpinner()).toBe(false);

    const { promise, resolve } = Promise.withResolvers<never>();
    api.mockReturnValue(promise);
    const played = wrapper.findAll("button").find((button) => button.text() === "Played")!;
    await played.trigger("click");
    expect(hasSpinner()).toBe(true);

    resolve(page(["Song"]));
    await flushPromises();
    expect(hasSpinner()).toBe(false);
    expect(wrapper.text()).toContain("Song");
    wrapper.unmount();
  });
});
