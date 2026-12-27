import { mount } from "@vue/test-utils";
import { createPinia } from "pinia";
import { describe, expect, it, vi } from "vitest";

import MediaArtwork from "@/components/streaming/overview/MediaArtwork.vue";

vi.mock("@/api/client", () => ({ attemptRefresh: () => Promise.resolve() }));

vi.mock("@/features/media/cover-color", () => ({ sampleCoverColor: () => null }));

vi.mock("@/features/media/generated-cover", () => ({
  generatedCover: () => ({ background: "rgb(255, 0, 0)", base: "#ff0000" }),
}));

const mountCover = () =>
  mount(MediaArtwork, {
    global: { plugins: [createPinia()] },
    props: { fileId: "f1", seed: "f1", skeleton: true, versionId: "v1" },
  });

describe("media artwork with a skeleton", () => {
  it("never shows the generated cover while the artwork loads and fades in", async () => {
    const wrapper = mountCover();
    const background = () => (wrapper.element as HTMLElement).style.background;
    expect(background()).toBe("");

    await wrapper.find("img").trigger("load");
    expect(background()).toBe("");
    expect(wrapper.classes()).toContain("bg-gray-500/15");
    expect(wrapper.classes()).not.toContain("animate-pulse");
    wrapper.unmount();
  });

  it("falls back to the generated cover once the artwork fails", async () => {
    const wrapper = mountCover();

    await wrapper.find("img").trigger("error");
    expect((wrapper.element as HTMLElement).style.background).toBe("rgb(255, 0, 0)");
    wrapper.unmount();
  });
});
