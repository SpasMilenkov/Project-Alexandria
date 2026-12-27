import { fixture, seed } from "@e2e/helpers/home-dashboard.js";
import { media } from "@e2e/helpers/media-overview.js";
import { type Page, type Route, expect, test } from "@playwright/test";

const DAY = 24 * 60 * 60_000;

// Noon keeps every entry on its own calendar day, whatever time the test runs at.
const noon = (daysAgo: number) => {
  const today = new Date();
  today.setHours(12, 0, 0, 0);

  return new Date(today.getTime() - daysAgo * DAY).toISOString();
};

const entry = (fileId: string, title: string, daysAgo: number, extra = {}) => ({
  id: `history-${fileId}`,
  fileId,
  title,
  artist: "The Alexandria Sessions",
  album: "First Light",
  duration: 240,
  isVideo: false,
  positionSeconds: 240,
  maxPositionReachedSeconds: 240,
  totalListenedSeconds: 750,
  qualifiedPlayCount: 3,
  lastPlayedAt: noon(daysAgo),
  hasFinished: true,
  lastAccessedAt: noon(daysAgo),
  createdAt: noon(daysAgo),
  updatedAt: null,
  ...extra,
});

const HISTORY = [
  entry("audio-0", "Song 1", 1),
  entry("audio-1", "Skipped song", 1, { qualifiedPlayCount: 0, totalListenedSeconds: 8 }),
  entry("video-0", "Film 1", 40, {
    artist: null,
    album: null,
    isVideo: true,
    hasFinished: false,
    positionSeconds: 3725,
  }),
  entry("audio-9", "Deleted song", 40),
];

const streamingApi = async (route: Route) => {
  const url = new URL(route.request().url());

  if (url.pathname === "/api/stream-history") {
    const qualified = url.searchParams.get("qualified");
    const items = HISTORY.filter(
      (item) => qualified === null || String(item.qualifiedPlayCount > 0) === qualified,
    );
    await route.fulfill({
      json: { items, totalCount: items.length, currentPage: 1, pageSize: 50, totalPages: 1 },
    });

    return true;
  }

  if (url.pathname === "/api/streaming/files/audio-0") {
    await route.fulfill({ json: media(false, 0) });

    return true;
  }

  if (url.pathname === "/api/streaming/files/video-0") {
    await route.fulfill({ json: media(true, 0) });

    return true;
  }

  if (url.pathname === "/api/streaming/files/audio-9") {
    await route.fulfill({ status: 404, json: { message: "Not found" } });

    return true;
  }

  return false;
};

const LONG_HISTORY = Array.from({ length: 120 }, (_, index) =>
  entry(`long-${index}`, `Long song ${index + 1}`, 1),
);

const longHistoryApi = async (route: Route) => {
  const url = new URL(route.request().url());
  if (url.pathname !== "/api/stream-history") return false;

  const currentPage = Number(url.searchParams.get("page"));
  const items = LONG_HISTORY.slice((currentPage - 1) * 50, currentPage * 50);
  await route.fulfill({
    json: { items, totalCount: LONG_HISTORY.length, currentPage, pageSize: 50, totalPages: 3 },
  });

  return true;
};

const open = async (page: Page, width: number, api = streamingApi) => {
  await page.setViewportSize({ width, height: 900 });
  await fixture(page, seed(), {}, undefined, api);
  await page.goto("/streaming/history");
  await expect(page.getByRole("heading", { name: "Playback history" })).toBeVisible();

  const list = page.getByRole("region", { name: "Playback history" });
  await expect(list.getByRole("listitem").first()).toBeVisible();

  return list;
};

const activeFile = (page: Page) =>
  page.evaluate(
    () =>
      (
        document.getElementById("app") as HTMLElement & {
          __vue_app__: {
            config: {
              globalProperties: {
                $pinia: { _s: Map<string, { activeFile: { fileId: string } | null }> };
              };
            };
          };
        }
      ).__vue_app__.config.globalProperties.$pinia._s.get("player")?.activeFile?.fileId ?? null,
  );

test("groups plays by day and shows the numbers without opening a row", async ({ page }) => {
  const list = await open(page, 1440);

  await expect(list.getByRole("heading").first()).toHaveText("Yesterday");
  await expect(list.getByRole("heading")).toHaveCount(2);

  const song = list.getByRole("listitem").filter({ hasText: "Song 1" });
  await expect(song).toContainText("The Alexandria Sessions");
  await expect(song).toContainText("First Light");
  await expect(song).toContainText("3 plays");
  await expect(song).toContainText("12m 30s listened");
  await expect(song.getByRole("link", { name: "Song 1" })).toHaveAttribute(
    "href",
    "/streaming/track/audio-0",
  );

  const film = list.getByRole("listitem").filter({ hasText: "Film 1" });
  await expect(film).toContainText("Video · stopped at 1:02:05");

  await page.getByRole("button", { name: "Brief listens", exact: true }).click();
  await expect(list.getByRole("listitem")).toHaveCount(1);
  await expect(list.getByRole("listitem")).toContainText("Brief listen");
});

test("plays a song or a video again and explains a file that is gone", async ({ page }) => {
  const list = await open(page, 1440);

  await list.getByRole("button", { name: "Play Song 1", exact: true }).click();
  await expect.poll(() => activeFile(page)).toBe("audio-0");

  await list.getByRole("button", { name: "Play Deleted song", exact: true }).click();
  await expect(page.getByText(/file was deleted or/u).first()).toBeVisible();
  expect(await activeFile(page)).toBe("audio-0");

  await list.getByRole("button", { name: "Play Film 1", exact: true }).click();
  await expect.poll(() => activeFile(page)).toBe("video-0");
  await expect(page.locator("video").first()).toBeVisible();
});

test("fits a phone without sideways scrolling", async ({ page }) => {
  const list = await open(page, 390);

  const overflow = await list
    .getByRole("listitem")
    .evaluateAll((items) => items.filter((item) => item.scrollWidth > item.clientWidth).length);
  expect(overflow).toBe(0);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
});

for (const { name, width, position, maxHeight } of [
  {
    name: "a desktop",
    width: 1440,
    position: "51 to 100 of 120",
    maxHeight: 60,
  },
  { name: "a phone", width: 360, position: "2 / 3", maxHeight: 100 },
]) {
  test(`keeps the pager pinned on ${name} and starts the next page at the top`, async ({
    page,
  }) => {
    const list = await open(page, width, longHistoryApi);
    const header = page.locator("header").filter({ hasText: "Playback history" });
    const pager = header.getByRole("navigation", { name: "History pages" });

    const pinnedAt = await header.evaluate((element) => {
      const scroller = element.closest(".overflow-y-auto")!;
      scroller.scrollTop = 1200;

      return element.getBoundingClientRect().top - scroller.getBoundingClientRect().top;
    });
    expect(pinnedAt).toBe(0);
    expect((await header.boundingBox())!.height).toBeLessThanOrEqual(maxHeight);

    await pager.getByRole("button", { name: "Next page", exact: true }).click();
    await expect(list.getByRole("listitem").first()).toContainText("Long song 51");
    await expect(header.getByText(position, { exact: true })).toBeVisible();
    await expect
      .poll(() => header.evaluate((element) => element.closest(".overflow-y-auto")!.scrollTop))
      .toBe(0);
  });
}
