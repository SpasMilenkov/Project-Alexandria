import { mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { nextTick } from "vue";

import type { NowPlaying } from "@/stores/player/types";

import FloatingVideoPlayer from "@/components/streaming/player/FloatingVideoPlayer.vue";
import { usePlayerStore } from "@/stores/stream-player";

vi.mock("vue-router", () => ({ useRouter: () => ({ push: vi.fn() }) }));

const video = (instanceId: number, restored = false): NowPlaying => ({
  ended: false,
  file: {
    album: null,
    artist: null,
    currentVersionId: "v1",
    duration: 180,
    fileId: `video-${instanceId}`,
    fileName: "clip.mp4",
    genre: null,
    isVideo: true,
    mimeType: "video/mp4",
    playlistItemId: null,
    segmentPrefix: null,
    title: null,
    transpilationJobId: "job",
    year: null,
  },
  instanceId,
  origin: "interrupt",
  restored,
});

const wrappers: ReturnType<typeof mount>[] = [];

const mountWindow = () => {
  const wrapper = mount(FloatingVideoPlayer, {
    attachTo: document.body,
    global: { stubs: { UButton: true, UIcon: true, transition: false } },
  });
  wrappers.push(wrapper);
  return wrapper.get("section");
};

const pointer = (type: string, x: number, y: number, buttons = 1) =>
  new PointerEvent(type, {
    bubbles: true,
    button: 0,
    buttons,
    clientX: x,
    clientY: y,
    pointerId: 1,
    pointerType: "mouse",
  });

beforeEach(() => {
  localStorage.clear();
  setActivePinia(createPinia());
  HTMLElement.prototype.setPointerCapture = vi.fn();
});

afterEach(() => {
  wrappers.splice(0).forEach((wrapper) => wrapper.unmount());
  vi.restoreAllMocks();
});

describe("floating video player", () => {
  it.each([
    { name: "was playing when its page closed", playing: true, shown: true },
    { name: "was paused when its page closed", playing: false, shown: false },
  ])("shows a video only if it $name: $shown", ({ playing, shown }) => {
    const store = usePlayerStore();
    store.nowPlaying = video(1);
    store.setIsPlaying(playing);

    expect(mountWindow().isVisible()).toBe(shown);
  });

  it("keeps a video brought back by a reload hidden until it plays", async () => {
    const store = usePlayerStore();
    store.nowPlaying = video(1, true);

    const card = mountWindow();
    expect(card.isVisible()).toBe(false);

    store.setIsPlaying(true);
    await nextTick();
    expect(card.isVisible()).toBe(true);
  });

  it("moves to the corner it is dropped nearest to, without pressing play", async () => {
    const store = usePlayerStore();
    store.nowPlaying = video(1);
    const toggle = vi.spyOn(store, "togglePlay");
    const card = mountWindow();
    const { element } = card;
    await nextTick();
    element.animate = vi.fn();
    expect(store.snapCorner).toBe("br");

    element.dispatchEvent(pointer("pointerdown", 900, 600));
    element.dispatchEvent(pointer("pointermove", 100, 80));
    await nextTick();
    vi.spyOn(element, "getBoundingClientRect").mockReturnValue(new DOMRect(10, 10, 350, 200));
    element.dispatchEvent(pointer("pointerup", 100, 80, 0));
    element.dispatchEvent(new MouseEvent("click", { bubbles: true }));
    await nextTick();

    expect(store.snapCorner).toBe("tl");
    expect((element as HTMLElement).style.top).not.toBe("");
    expect(toggle).not.toHaveBeenCalled();

    element.dispatchEvent(pointer("pointerdown", 100, 80));
    element.dispatchEvent(pointer("pointerup", 100, 80, 0));
    element.dispatchEvent(new MouseEvent("click", { bubbles: true }));
    expect(toggle).toHaveBeenCalledOnce();
  });
});
