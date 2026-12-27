import { createPinia, setActivePinia } from "pinia";
import { beforeEach, describe, expect, it } from "vitest";

import { usePlayerControls } from "@/composables/usePlayerControls";
import { usePlayerStore } from "@/stores/stream-player";

const wheel = (deltaY: number, init: WheelEventInit = {}) =>
  new WheelEvent("wheel", { cancelable: true, deltaY, ...init });

describe("volume wheel", () => {
  beforeEach(() => {
    setActivePinia(createPinia());
    usePlayerStore().setVolume(0.5);
  });

  it.each([48, 100, 120, 240])("moves one step for a mouse notch of %i pixels", (pixels) => {
    const store = usePlayerStore();
    const { onVolumeWheel } = usePlayerControls();

    onVolumeWheel(wheel(-pixels));
    expect(store.volume).toBe(0.55);

    onVolumeWheel(wheel(pixels));
    expect(store.volume).toBe(0.5);
  });

  it("adds small touchpad moves up to a step", () => {
    const store = usePlayerStore();
    const { onVolumeWheel } = usePlayerControls();

    for (let move = 0; move < 3; move++) onVolumeWheel(wheel(-10));
    expect(store.volume).toBe(0.5);

    onVolumeWheel(wheel(-10));
    expect(store.volume).toBe(0.55);
  });

  it("keeps the page still, but leaves zooming with ctrl to the browser", () => {
    const store = usePlayerStore();
    const { onVolumeWheel } = usePlayerControls();

    const turn = wheel(100);
    onVolumeWheel(turn);
    expect(turn.defaultPrevented).toBe(true);

    const zoom = wheel(100, { ctrlKey: true });
    onVolumeWheel(zoom);
    expect(zoom.defaultPrevented).toBe(false);
    expect(store.volume).toBe(0.45);
  });

  it("unmutes to the last quiet level after turning down to silence", () => {
    const store = usePlayerStore();
    const { onVolumeWheel, toggleMute } = usePlayerControls();

    for (let notch = 0; notch < 12; notch++) onVolumeWheel(wheel(100));
    expect(store.volume).toBe(0);

    toggleMute();
    expect(store.volume).toBe(0.05);
  });
});
