import { PiniaColada, useQueryCache } from "@pinia/colada";
import { createPinia } from "pinia";
import { afterEach, describe, expect, it, vi } from "vitest";
import { createApp, defineComponent } from "vue";

import { directoryApi } from "@/api/directory";
import { HomeQuickAccessStyle, HomeQuickUploadStyle, HomeWidgetType } from "@/enums/home-widget";
import {
  cloneHomeSettings,
  createHomeWidget,
  defaultHomeLayout,
  setSeparateMobileLayout,
} from "@/features/home/layout";
import {
  HOME_ACCESS_ROWS,
  HOME_ACCESS_TILES,
  homeAccessChipHeight,
  homeAccessGrid,
} from "@/features/home/widgets/quick";
import { DIRECTORY_QUERY_KEYS } from "@/queries/directories";
import { homeFavoriteFolders } from "@/queries/home-widgets";

afterEach(() => vi.restoreAllMocks());

describe("Home quick widget preferences and queries", () => {
  it("defaults existing saved widgets and keeps mobile style edits separate", () => {
    const existing = createHomeWidget(HomeWidgetType.QuickAccess, "folders");
    const document = cloneHomeSettings({
      initialized: true,
      showWidgetTitles: false,
      showHeaderGreeting: true,
      useSeparateMobileLayout: false,
      desktop: { ...defaultHomeLayout(), widgets: [existing] },
      mobile: null,
    });

    setSeparateMobileLayout(document, true);
    document.mobile!.widgets[0]!.options.quickAccessStyle = HomeQuickAccessStyle.Chips;

    expect(document.desktop.widgets[0]!.options.quickAccessStyle).toBe(HomeQuickAccessStyle.Tiles);
    expect(document.desktop.widgets[0]!.options.quickUploadStyle).toBe(
      HomeQuickUploadStyle.DropZone,
    );
    expect(document.mobile!.widgets[0]!.options.quickAccessStyle).toBe(HomeQuickAccessStyle.Chips);
  });

  it("requests a bounded live favorite page with owner and session isolation", async () => {
    const search = vi.spyOn(directoryApi, "searchDirectory").mockResolvedValue({
      currentPage: 0,
      items: [],
      pageSize: 20,
      totalCount: 0,
      totalPages: 0,
      hasNext: false,
      hasPrevious: false,
    });
    const app = createApp(defineComponent({ render: () => null }));
    app.use(createPinia());
    app.use(PiniaColada);
    const cache = app.runWithContext(() => useQueryCache());
    const options = homeFavoriteFolders({ userId: "alice", epoch: 1 });
    const entry = cache.ensure(options);

    await cache.fetch(entry);

    expect(search).toHaveBeenCalledWith({
      ownerId: "alice",
      isStarred: true,
      isDeleted: false,
      page: 0,
      pageSize: 20,
    });
    expect(entry.state.value.data).toEqual({
      userId: "alice",
      epoch: 1,
      value: expect.objectContaining({ items: [] }),
    });
    expect(options.key).not.toEqual(homeFavoriteFolders({ userId: "bob", epoch: 1 }).key);
    expect(options.key).not.toEqual(homeFavoriteFolders({ userId: "alice", epoch: 2 }).key);
    expect(homeFavoriteFolders({ userId: "", epoch: 1 }).enabled).toBe(false);

    const refresh = cache.getEntries({ key: [...DIRECTORY_QUERY_KEYS.root, "favorites"] });
    expect(refresh).toContain(entry);
    app.unmount();
  });
});

describe("Home quick access fitting", () => {
  it("fits six tiles in a three by two card and fills its height", () => {
    const grid = homeAccessGrid({ width: 262, height: 126 }, 7, HOME_ACCESS_TILES);

    expect(grid).toMatchObject({ columns: 3, shown: 6 });
    expect(grid.height * 2 + HOME_ACCESS_TILES.gap).toBeCloseTo(126);
  });

  it("spreads two rows evenly instead of leaving one tile on its own", () => {
    const grid = homeAccessGrid({ width: 558, height: 126 }, 7, HOME_ACCESS_TILES);

    expect(grid).toMatchObject({ columns: 4, rows: 2, shown: 7 });
  });

  it("puts a few favorites side by side and stops them from growing forever", () => {
    const grid = homeAccessGrid({ width: 739, height: 350 }, 2, HOME_ACCESS_TILES);

    expect(grid).toMatchObject({ columns: 2, width: 176, height: 128 });
  });

  it("keeps a list in one column until it runs out of rows", () => {
    const tall = homeAccessGrid({ width: 739, height: 350 }, 7, HOME_ACCESS_ROWS);
    const low = homeAccessGrid({ width: 558, height: 126 }, 7, HOME_ACCESS_ROWS);

    expect(tall.columns).toBe(1);
    expect(low).toMatchObject({ columns: 2, shown: 6 });
  });

  it("shrinks chips only when the larger ones would not fit", () => {
    const names = ["Documents", "Photos", "Projects 2026", "Backups", "Music"];

    expect(homeAccessChipHeight({ width: 1150, height: 126 }, names)).toBeGreaterThanOrEqual(32);
    expect(homeAccessChipHeight({ width: 163, height: 126 }, names)).toBeLessThan(32);
  });
});
