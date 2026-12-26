import { PiniaColada } from "@pinia/colada";
import { flushPromises } from "@vue/test-utils";
import { createPinia } from "pinia";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { createApp, defineComponent, h, nextTick, ref } from "vue";

import type { SidebarSettings } from "@/api/settings";

import { useSidebarPins } from "@/composables/useSidebarPins";
import { buildSidebarSections } from "@/features/navigation/sidebar";
import { reorderPins, splitPinned } from "@/features/navigation/sidebar-pins";
import { useAuthStore } from "@/stores/auth";

const api = vi.hoisted(() => ({ getSidebar: vi.fn(), updateSidebar: vi.fn() }));
const toast = vi.hoisted(() => ({ error: vi.fn() }));
vi.mock("@/api/settings", () => ({ settingsApi: api }));
vi.mock("@/composables/useAppToast", () => ({ useAppToast: () => toast }));

const sections = () => buildSidebarSections({ isAdmin: true, streamingEnabled: true });

const labels = (items: { label: string }[]) => items.map((item) => item.label);

describe("pinned pages", () => {
  it("move out of their section and keep the pinned order", () => {
    const split = splitPinned(sections(), ["/streaming/music", "/notes"]);

    expect(labels(split.pinned)).toEqual(["Music", "Notes"]);
    const rest = split.sections.flatMap((section) => labels(section.items));
    expect(rest).not.toContain("Music");
    expect(rest).not.toContain("Notes");
  });

  it("leave no empty section behind", () => {
    const media = sections().find((section) => section.id === "media")!;
    const split = splitPinned(
      sections(),
      media.items.map((item) => item.to),
    );

    expect(split.sections.map((section) => section.id)).toEqual(["library", "admin"]);
  });

  it("keep the place of a page that is hidden for now", () => {
    const pins = ["/notes", "/streaming/music", "/gallery"];
    const member = buildSidebarSections({ isAdmin: false, streamingEnabled: false });

    expect(labels(splitPinned(member, pins).pinned)).toEqual(["Notes", "Photos"]);
    expect(reorderPins(pins, ["/gallery", "/notes"])).toEqual([
      "/gallery",
      "/streaming/music",
      "/notes",
    ]);
  });
});

describe("saved pins", () => {
  let server: string[] = [];
  const cleanups: (() => void)[] = [];

  const mountPins = (userId = "ana") => {
    const pinia = createPinia();
    const auth = useAuthStore(pinia);
    auth.user = { user: { id: userId } } as never;
    const isOpen = ref(true);
    let pins = {} as ReturnType<typeof useSidebarPins>;

    const Dashboard = defineComponent({
      setup() {
        pins = useSidebarPins(sections);

        return () => null;
      },
    });
    const app = createApp({ render: () => (isOpen.value ? h(Dashboard) : null) });
    app.use(pinia);
    app.use(PiniaColada, {});
    app.mount(document.createElement("div"));

    const close = () => {
      app.unmount();
    };
    cleanups.push(close);

    const show = async (value: boolean) => {
      isOpen.value = value;
      await nextTick();
    };

    return {
      auth,
      close,
      comeBack: () => show(true),
      leave: () => show(false),
      get pins() {
        return pins;
      },
    };
  };

  /** Keeps the next request for the list waiting until the returned function runs. */
  const holdNextLoad = () => {
    let release = () => {};
    const released = new Promise<void>((resolve) => {
      release = resolve;
    });
    api.getSidebar.mockImplementationOnce(async () => {
      const pinnedPages = [...server];
      await released;

      return { pinnedPages };
    });

    return release;
  };

  beforeEach(() => {
    localStorage.clear();
    server = [];
    toast.error.mockReset();
    api.getSidebar.mockReset().mockImplementation(async () => ({ pinnedPages: [...server] }));
    api.updateSidebar.mockReset().mockImplementation(async (payload: SidebarSettings) => {
      server = [...payload.pinnedPages];

      return { pinnedPages: [...server] };
    });
  });

  afterEach(() => {
    cleanups.splice(0).forEach((close) => {
      close();
    });
  });

  it("show right away on the next visit, then follow the server", async () => {
    server = ["/notes"];
    const first = mountPins();
    await flushPromises();
    expect(labels(first.pins.pinned.value)).toEqual(["Notes"]);
    first.close();

    server = ["/gallery"];
    const { pins } = mountPins();
    expect(labels(pins.pinned.value)).toEqual(["Notes"]);

    await flushPromises();
    expect(labels(pins.pinned.value)).toEqual(["Photos"]);
  });

  it("belong to one user", async () => {
    server = ["/notes"];
    const ana = mountPins("ana");
    await flushPromises();
    ana.close();

    expect(mountPins("ben").pins.pinned.value).toEqual([]);
  });

  it("keep what another device changed in the meantime", async () => {
    server = ["/notes", "/gallery"];
    const { pins } = mountPins();
    await flushPromises();

    server = ["/gallery", "/dashboard/tags"];
    pins.reorder(["/gallery", "/notes"]);
    pins.pin("/dashboard/trash");
    await flushPromises();

    expect(server).toEqual(["/gallery", "/dashboard/tags", "/dashboard/trash"]);
    expect(labels(pins.pinned.value)).toEqual(["Photos", "Tags", "Trash"]);
  });

  it("add a change made before the server's list has loaded to that list", async () => {
    server = ["/gallery"];
    const { pins } = mountPins();

    pins.pin("/notes");
    expect(labels(pins.pinned.value)).toEqual(["Notes"]);

    await flushPromises();
    expect(server).toEqual(["/gallery", "/notes"]);
    expect(labels(pins.pinned.value)).toEqual(["Photos", "Notes"]);
  });

  it("save quick changes one after another", async () => {
    const { pins } = mountPins();
    await flushPromises();

    let finishFirst = () => {};
    api.updateSidebar.mockImplementationOnce(async (payload: SidebarSettings) => {
      await new Promise<void>((resolve) => {
        finishFirst = resolve;
      });
      server = [...payload.pinnedPages];

      return payload;
    });

    pins.pin("/notes");
    await flushPromises();
    pins.pin("/gallery");
    pins.unpin("/notes");
    await flushPromises();
    expect(api.updateSidebar).toHaveBeenCalledTimes(1);
    expect(labels(pins.pinned.value)).toEqual(["Photos"]);

    finishFirst();
    await flushPromises();
    expect(server).toEqual(["/gallery"]);
    expect(labels(pins.pinned.value)).toEqual(["Photos"]);
  });

  it("go back to the last saved list when a save fails", async () => {
    server = ["/notes"];
    const { pins } = mountPins();
    await flushPromises();
    api.updateSidebar.mockRejectedValueOnce(new Error("offline"));

    pins.pin("/gallery");
    expect(labels(pins.pinned.value)).toEqual(["Notes", "Photos"]);
    await flushPromises();
    expect(labels(pins.pinned.value)).toEqual(["Notes"]);
    expect(toast.error).toHaveBeenCalledOnce();

    pins.pin("/dashboard/tags");
    await flushPromises();
    expect(server).toEqual(["/notes", "/dashboard/tags"]);
  });

  it("show when their list arrived while the dashboard was closed", async () => {
    server = ["/notes"];
    const loaded = holdNextLoad();
    const view = mountPins();
    await view.leave();
    loaded();
    await flushPromises();

    await view.comeBack();
    expect(labels(view.pins.pinned.value)).toEqual(["Notes"]);
  });

  it("are all saved when the dashboard closes and opens during a save", async () => {
    const view = mountPins();
    await flushPromises();
    const loaded = holdNextLoad();

    view.pins.pin("/notes");
    await flushPromises();
    await view.leave();
    await view.comeBack();
    view.pins.pin("/gallery");
    await flushPromises();
    loaded();
    await flushPromises();

    expect(server).toEqual(["/notes", "/gallery"]);
    expect(labels(view.pins.pinned.value)).toEqual(["Notes", "Photos"]);
  });

  it("ignore an older list that another tab stores in the browser", async () => {
    const { pins } = mountPins();
    await flushPromises();
    pins.pin("/notes");
    await flushPromises();

    const [key] = Object.keys(localStorage).filter((name) => name.includes("pinned-pages"));
    localStorage.setItem(key!, "[]");
    globalThis.dispatchEvent(
      new StorageEvent("storage", { key, newValue: "[]", storageArea: localStorage }),
    );
    await flushPromises();
    expect(labels(pins.pinned.value)).toEqual(["Notes"]);
  });

  it("never reach the account that signs in during a save", async () => {
    const { auth, pins } = mountPins("ana");
    await flushPromises();
    const loaded = holdNextLoad();

    pins.pin("/notes");
    await flushPromises();
    auth.user = { user: { id: "ben" } } as never;
    await nextTick();
    loaded();
    await flushPromises();

    expect(api.updateSidebar).not.toHaveBeenCalled();
    expect(toast.error).not.toHaveBeenCalled();
    expect(pins.pinned.value).toEqual([]);
  });
});
