import { fixture, seed } from "@e2e/helpers/home-dashboard.js";
import { type Page, type Route, expect, test } from "@playwright/test";

// The wire values of JobStatus.
const QUEUED = 0;
const PROCESSING = 1;
const READY = 3;
const FAILED = 4;
const CANCELLED = 5;

const PAGE_SIZE = 50;

const MINUTE = 60_000;
const ERROR = `ffmpeg failed during 'hls' on '/tmp/work/film.mkv' (exit 1): ${"no frame ".repeat(60)}`;

interface Job {
  id: string;
  versionId: string;
  status: number;
  isVideo: boolean;
  progressPercent: number;
  retryCount: number;
  errorDetail?: string;
  fileName: string;
  versionNumber: number;
  audioRungs: number[];
  videoRungs: number[];
  startedAt?: string;
  completedAt?: string;
  createdAt: string;
  representations: unknown[];
}

const job = (fileName: string, status: number, minutesAgo: number, extra: Partial<Job> = {}) => {
  const createdAt = new Date(Date.now() - minutesAgo * MINUTE).toISOString();

  return {
    id: `job-${fileName}`,
    versionId: `version-${fileName}`,
    status,
    isVideo: false,
    progressPercent: status === READY ? 100 : 0,
    retryCount: 0,
    fileName,
    versionNumber: 1,
    audioRungs: [0, 1, 2],
    videoRungs: [],
    createdAt,
    representations: [],
    ...extra,
  } satisfies Job;
};

// Enough finished songs to push the old failure off the first page the server returns.
const library = (): Job[] => [
  job("Waiting song.flac", QUEUED, 1),
  job("Running song.flac", PROCESSING, 2, { progressPercent: 40 }),
  job("Cancelled song.flac", CANCELLED, 3),
  ...Array.from({ length: 60 }, (_, index) =>
    job(`Song ${index}.flac`, READY, 10 + index, {
      startedAt: "2026-10-01T10:00:00Z",
      completedAt: "2026-10-01T10:01:30Z",
    }),
  ),
  job("Broken film.mkv", FAILED, 20 * 24 * 60, {
    isVideo: true,
    audioRungs: [],
    videoRungs: [0, 3],
    errorDetail: ERROR,
  }),
];

// The sidebar and the toasts are lists too.
const list = (page: Page) =>
  page.getByRole("region", { name: "Conversions", exact: true }).getByRole("listitem");

const row = (page: Page, name: string) => list(page).filter({ hasText: name });

const open = async (page: Page, jobs = library()) => {
  const updates: Record<string, unknown>[] = [];

  await fixture(page, seed(), {}, undefined, async (route: Route) => {
    const url = new URL(route.request().url());

    if (url.pathname === "/api/streaming/update-transpilation-status") {
      const update = route.request().postDataJSON() as { jobId: string; status: number };
      updates.push(update);
      const target = jobs.find(({ id }) => id === update.jobId);
      if (target) target.status = update.status;
      await route.fulfill({ json: {} });

      return true;
    }

    if (url.pathname !== "/api/streaming/jobs") return false;

    const { searchParams } = url;
    const status = searchParams.get("status");
    const isVideo = searchParams.get("isVideo");
    const createdAfter = searchParams.get("createdAfter");
    const createdBefore = searchParams.get("createdBefore");
    const size = Number(searchParams.get("pageSize") ?? PAGE_SIZE);
    const current = Number(searchParams.get("page") ?? 1);
    const matches = jobs.filter(
      (item) =>
        (status === null || item.status === Number(status)) &&
        (isVideo === null || String(item.isVideo) === isVideo) &&
        (createdAfter === null || item.createdAt >= createdAfter) &&
        (createdBefore === null || item.createdAt <= createdBefore),
    );

    await route.fulfill({
      json: {
        items: matches.slice((current - 1) * size, current * size),
        totalCount: matches.length,
        currentPage: current,
        pageSize: size,
        totalPages: Math.ceil(matches.length / size),
      },
    });

    return true;
  });

  await page.goto("/streaming/jobs");
  await expect(page.getByRole("heading", { name: "Conversions", exact: true })).toBeVisible();
  await expect(list(page).first()).toBeVisible();

  return updates;
};

test("lists what needs attention first and explains a failure at full width", async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  await open(page);

  const rows = list(page);
  await expect(rows.nth(0)).toContainText("Broken film.mkv");
  await expect(rows.nth(0)).toContainText("Failed, couldn't convert the file");
  await expect(rows.nth(0)).toContainText("360p, 1080p");
  await expect(rows.nth(1)).toContainText("Running song.flac");
  await expect(rows.nth(1)).toContainText("40%");
  await expect(rows.nth(2)).toContainText("Waiting song.flac");
  await expect(rows.nth(3)).toContainText("Cancelled song.flac");
  await expect(rows.nth(4)).toContainText("96, 128, 192 kbps");
  await expect(rows.nth(4)).toContainText("1m 30s");

  await rows.nth(0).getByRole("button", { name: "Details", exact: true }).click();

  const panel = rows.nth(0).locator("[data-error-detail]");
  await expect(panel).toContainText("no frame");

  const rowBox = (await rows.nth(0).boundingBox())!;
  const panelBox = (await panel.boundingBox())!;
  expect(panelBox.width).toBeGreaterThan(rowBox.width - 40);
});

test("retries with the same qualities or with chosen ones", async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  const updates = await open(page);

  await row(page, "Broken film.mkv").getByRole("button", { name: "Try again" }).click();
  await expect(row(page, "Broken film.mkv")).toContainText("Waiting");
  expect(updates).toEqual([{ jobId: "job-Broken film.mkv", status: QUEUED }]);

  await row(page, "Song 0.flac").getByRole("button", { name: "Convert again" }).click();
  await page.getByRole("button", { name: "320", exact: true }).click();
  await page.getByRole("button", { name: "Convert", exact: true }).click();
  await expect(row(page, "Song 0.flac")).toContainText("Waiting");
  expect(updates[1]).toEqual({
    jobId: "job-Song 0.flac",
    status: QUEUED,
    audioRungs: [0, 1, 2, 4],
  });
});

test("filters by status, type and date added", async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  await open(page);

  const statuses = page.getByRole("group", { name: "Status", exact: true });
  await expect(statuses.getByRole("button")).toHaveText([
    /All\s*64/u,
    /Failed\s*1/u,
    /Converting\s*1/u,
    /Waiting\s*1/u,
    /Ready\s*60/u,
    /Cancelled\s*1/u,
  ]);

  await statuses.getByRole("button", { name: /^Waiting/u }).click();
  await expect(list(page)).toHaveCount(1);
  await expect(row(page, "Waiting song.flac")).toBeVisible();

  await statuses.getByRole("button", { name: /^All/u }).click();
  await page.getByRole("button", { name: "Video", exact: true }).click();
  await expect(list(page)).toHaveCount(1);
  await expect(row(page, "Broken film.mkv")).toBeVisible();

  await page
    .getByRole("group", { name: "Media type" })
    .getByRole("button", { name: "All", exact: true })
    .click();
  await page.getByRole("button", { name: "Added: Any time" }).click();
  await page.getByRole("button", { name: "Last 7 days", exact: true }).click();
  await expect(row(page, "Running song.flac")).toBeVisible();
  await expect(row(page, "Broken film.mkv")).toHaveCount(0);
  await expect(statuses.getByRole("button", { name: /^All/u })).toHaveText(/63/u);

  await page.getByRole("button", { name: "Added: Last 7 days" }).click();
  await page.getByRole("button", { name: "Clear", exact: true }).click();
  await expect(row(page, "Broken film.mkv")).toBeVisible();
  await expect(page.getByRole("button", { name: "Added: Any time" })).toBeVisible();
});

test("fits a phone without sideways scrolling", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await open(page);

  const failed = row(page, "Broken film.mkv");
  await expect(failed.getByRole("button", { name: "Try again" })).toBeVisible();
  await failed.getByRole("button", { name: "Details", exact: true }).click();
  await expect(failed.locator("[data-error-detail]")).toBeVisible();

  const overflow = await list(page).evaluateAll(
    (items) => items.filter((item) => item.scrollWidth > item.clientWidth).length,
  );
  expect(overflow).toBe(0);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);

  await page.getByRole("button", { name: "Added: Any time" }).click();
  const popup = page.getByRole("dialog", { name: "Added: Any time" });
  await expect(popup.getByRole("application")).toBeInViewport({ ratio: 1 });
  await expect(popup).toBeInViewport({ ratio: 1 });
});

for (const { name, width, filtersPinned } of [
  { name: "a desktop", width: 1440, filtersPinned: true },
  { name: "a phone", width: 390, filtersPinned: false },
]) {
  test(`keeps the pager pinned on ${name} and starts the next page at the top`, async ({
    page,
  }) => {
    await page.setViewportSize({ width, height: 900 });
    await open(page);

    const pageRoot = page.locator(".overflow-y-auto").filter({ has: list(page) });
    const pager = page.getByRole("navigation", { name: "Conversion pages" });
    const statuses = page.getByRole("group", { name: "Status", exact: true });

    await pageRoot.evaluate((element) => {
      element.scrollTop = 1200;
    });
    await expect(pager).toBeInViewport({ ratio: 1 });
    expect(await statuses.evaluate((element) => element.getBoundingClientRect().bottom > 0)).toBe(
      filtersPinned,
    );

    await pager.getByRole("button", { name: "Next page", exact: true }).click();
    await expect(list(page).first()).toContainText("Song 47.flac");
    await expect.poll(() => pageRoot.evaluate((element) => element.scrollTop)).toBe(0);
  });
}

test("steps back when the last row of the last page leaves the list", async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  await open(
    page,
    Array.from({ length: PAGE_SIZE + 1 }, (_, index) =>
      job(`Broken song ${index}.flac`, FAILED, index + 1, { errorDetail: ERROR }),
    ),
  );

  await page
    .getByRole("group", { name: "Status", exact: true })
    .getByRole("button", { name: /^Failed/u })
    .click();
  const pager = page.getByRole("navigation", { name: "Conversion pages" });
  await pager.getByRole("button", { name: "Next page", exact: true }).click();
  await expect(list(page)).toHaveCount(1);

  await list(page).getByRole("button", { name: "Try again" }).click();
  await expect(list(page)).toHaveCount(PAGE_SIZE);
  await expect(list(page).first()).toContainText("Broken song 0.flac");
  await expect(pager).toHaveCount(0);
});

test("never mixes rows of the previous filter into the next one", async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  await open(page, [
    ...Array.from({ length: 30 }, (_, index) =>
      job(`Film ${index}.mkv`, READY, index + 1, { isVideo: true }),
    ),
    ...Array.from({ length: 30 }, (_, index) => job(`Song ${index}.flac`, READY, 100 + index)),
    job("Broken film.mkv", FAILED, 1000, { isVideo: true, errorDetail: ERROR }),
  ]);

  const { promise: released, resolve: release } = Promise.withResolvers<void>();
  await page.route("**/api/streaming/jobs?*", async (route) => {
    const { searchParams } = new URL(route.request().url());
    if (searchParams.get("isVideo") === "false" && searchParams.has("status")) await released;
    await route.fallback();
  });

  const pager = page.getByRole("navigation", { name: "Conversion pages" });
  await expect(pager).toBeVisible();
  await page
    .getByRole("group", { name: "Media type" })
    .getByRole("button", { name: "Music", exact: true })
    .click();

  // The 30 songs fit on one page, so the pager leaves as soon as they have arrived.
  await expect(pager).toHaveCount(0);
  await expect(row(page, "Broken film.mkv")).toBeVisible();
  await expect(row(page, "Film 0.mkv")).toBeVisible();

  release();
  await expect(list(page)).toHaveCount(30);
  await expect(row(page, ".mkv")).toHaveCount(0);
});
