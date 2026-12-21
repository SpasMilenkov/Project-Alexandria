import { mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { defineComponent, nextTick, ref } from "vue";

import { useSeekScrub } from "@/composables/useSeekScrub";

const createScrub = () => {
  const currentTime = ref(10);
  const seek = vi.fn();

  const wrapper = mount(
    defineComponent({
      setup: () => ({ scrub: useSeekScrub({ currentTime, seek }) }),
      render: () => null,
    }),
  );

  return { wrapper, currentTime, seek, scrub: wrapper.vm.scrub };
};

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

describe("useSeekScrub", () => {
  it("moves the bar while dragging and seeks once on release", () => {
    const { wrapper, seek, scrub } = createScrub();

    scrub.scrub(40);
    scrub.scrub(80);
    scrub.scrub(120);

    expect(seek).not.toHaveBeenCalled();
    expect(scrub.shownSeconds.value).toBe(120);

    scrub.release();

    expect(seek).toHaveBeenCalledOnce();
    expect(seek).toHaveBeenCalledWith(120);
    wrapper.unmount();
  });

  it("holds the target until playback reaches it", async () => {
    const { wrapper, currentTime, scrub } = createScrub();

    scrub.scrub(120);
    scrub.release();
    currentTime.value = 11;
    await nextTick();

    expect(scrub.shownSeconds.value).toBe(120);

    currentTime.value = 120.4;
    await nextTick();
    currentTime.value = 121;
    await nextTick();

    expect(scrub.shownSeconds.value).toBe(121);
    wrapper.unmount();
  });

  it("follows playback again when the seek never lands", async () => {
    const { wrapper, currentTime, scrub } = createScrub();

    scrub.scrub(120);
    scrub.release();
    vi.advanceTimersByTime(2000);
    currentTime.value = 12;
    await nextTick();

    expect(scrub.shownSeconds.value).toBe(12);
    wrapper.unmount();
  });

  it("does not seek on a release without a drag", () => {
    const { wrapper, seek, scrub } = createScrub();

    scrub.release();

    expect(seek).not.toHaveBeenCalled();
    expect(scrub.shownSeconds.value).toBe(10);
    wrapper.unmount();
  });
});
