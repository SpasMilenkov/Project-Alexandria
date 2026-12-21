import { mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { computed, defineComponent, h, ref } from "vue";

import { hostSharedVideo, useVideoSurface } from "@/composables/useSharedVideo";
import { usePlayerStore } from "@/stores/stream-player";

const wrappers: ReturnType<typeof mount>[] = [];

const mountSurface = (name: string, isFloating = false) => {
  const wrapper = mount(
    defineComponent({
      setup: () => {
        const slot = ref<HTMLElement | null>(null);
        useVideoSurface({ isFloating, slot });

        return () => h("div", { ref: slot, "data-surface": name });
      },
    }),
    { attachTo: document.body },
  );
  wrappers.push(wrapper);
  return wrapper;
};

const host = () => {
  const home = document.createElement("div");
  document.body.append(home);
  const element = document.createElement("video");
  const release = hostSharedVideo({
    element,
    home,
    autoResumedAt: ref<number | null>(null),
    isStarting: computed(() => false),
    resumePrompt: ref<{ positionSeconds: number } | null>(null),
    acceptResumePrompt: vi.fn(),
    dismissResumePrompt: vi.fn(),
  });
  return { element, home, release };
};

let release = () => {};

beforeEach(() => {
  localStorage.clear();
  setActivePinia(createPinia());
});

afterEach(() => {
  wrappers.splice(0).forEach((wrapper) => wrapper.unmount());
  release();
  document.body.innerHTML = "";
});

describe("shared video", () => {
  it("moves one element to the newest surface and back home", () => {
    const shared = host();
    ({ release } = shared);
    expect(shared.element.parentElement).toBe(shared.home);

    const floating = mountSurface("window", true);
    expect(shared.element.parentElement).toBe(floating.element);
    expect(usePlayerStore().videoSurfaces).toBe(0);

    const page = mountSurface("page");
    expect(shared.element.parentElement).toBe(page.element);
    expect(usePlayerStore().videoSurfaces).toBe(1);

    floating.unmount();
    expect(shared.element.parentElement).toBe(page.element);

    page.unmount();
    expect(shared.element.parentElement).toBe(shared.home);
    expect(usePlayerStore().videoSurfaces).toBe(0);
  });

  it("gives the element to a page that was there before the engine", () => {
    const page = mountSurface("page");
    const shared = host();
    ({ release } = shared);

    expect(shared.element.parentElement).toBe(page.element);
  });
});
