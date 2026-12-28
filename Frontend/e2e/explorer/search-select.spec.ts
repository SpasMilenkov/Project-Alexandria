import { fixture, seed } from "@e2e/helpers/home-dashboard.js";
import { type Page, expect, test } from "@playwright/test";

const directoryId = "20202020-2020-4020-8020-202020202020";
const PAGE_COUNT = 3;
const PAGE_SIZE = 25;

const listedFile = (index: number) => ({
  createdAt: "2026-10-01T12:00:00Z",
  currentVersion: {
    createdAt: "2026-10-01T12:00:00Z",
    id: `version-${index}`,
    isDeleted: false,
    isEncrypted: false,
    mimeType: "application/pdf",
    size: 1024,
    versionNumber: 1,
  },
  deletedAt: null as string | null,
  directoryId,
  fileId: `file-${index}`,
  fileName: `report-${index}.pdf`,
  isStarred: false,
  mimeType: "application/pdf",
  owner: { email: "alex@example.test", id: "home-fixture", name: "Alex" },
  tags: [],
  updatedAt: null,
});

const deletedFolder = {
  createdAt: "2026-10-01T12:00:00Z",
  id: "folder-900",
  isStarred: false,
  name: "Old archive",
  ownerUserDto: { email: "alex@example.test", id: "home-fixture", name: "Alex" },
  parentId: null,
  size: 1024,
  updatedAt: "2026-10-02T12:00:00Z",
};

const listing = (items: unknown[], page = 1, totalPages = 1) => ({
  currentPage: page,
  hasNext: page < totalPages,
  hasPrevious: page > 1,
  items,
  pageSize: PAGE_SIZE,
  totalCount: items.length * totalPages,
  totalPages,
});

const trashItem = (name: string, isDirectory: boolean) => ({
  deletedAt: "2026-10-02T12:00:00Z",
  directoryCount: 0,
  fileCount: isDirectory ? 1 : 0,
  id: name,
  isDirectory,
  location: [],
  name,
  restorableUntil: "2026-11-01T12:00:00Z",
  size: 1024,
});

const openExplorer = async (page: Page, result: ReturnType<typeof listedFile>) => {
  const requestedPages: number[] = [];

  await fixture(page, seed(), {}, undefined, async (route) => {
    const url = new URL(route.request().url());
    const path = url.pathname;

    if (path === "/api/files/search") {
      await route.fulfill({ json: listing([result]) });

      return true;
    }

    if (path === "/api/directories/search" && url.searchParams.get("isDeleted") === "true") {
      await route.fulfill({ json: listing([deletedFolder]) });

      return true;
    }

    if (path === "/api/trash") {
      const name = url.searchParams.get("nameContains");
      const items = [trashItem(result.fileName, false), trashItem(deletedFolder.name, true)];

      await route.fulfill({ json: listing(items.filter((item) => !name || item.name === name)) });

      return true;
    }

    if (path === `/api/files/directory/${directoryId}`) {
      const number = Number(url.searchParams.get("page"));
      const first = (number - 1) * PAGE_SIZE;
      const items = Array.from({ length: PAGE_SIZE }, (_, index) => listedFile(first + index));

      requestedPages.push(number);
      await route.fulfill({ json: listing(items, number, PAGE_COUNT) });

      return true;
    }

    if (path.startsWith("/api/directories/") || path.startsWith("/api/files/")) {
      await route.fulfill({ json: listing([]) });

      return true;
    }

    return false;
  });

  await page.goto("/dashboard");
  await expect(page.getByRole("heading", { name: "Nothing here yet" })).toBeVisible();

  return requestedPages;
};

const jumpTo = async (page: Page, browserName: string, fileName: string) => {
  // Nuxt UI binds "meta" to Cmd for a Mac user agent, which Playwright's WebKit reports.
  await page.keyboard.press(browserName === "webkit" ? "Meta+/" : "Control+/");
  await expect(page.getByRole("dialog")).toBeVisible();

  await page.keyboard.type("report");
  await expect(page.getByRole("option").filter({ hasText: fileName })).toBeVisible();
  await page.keyboard.press("ArrowDown");
  await page.keyboard.press("Enter");
  await expect(page.getByRole("dialog")).toBeHidden();
};

const row = (page: Page, fileId: string) => page.locator(`[data-file-id="${fileId}"]`);

test("a file found by search is selected, also on a later page of its folder", async ({
  browserName,
  page,
}) => {
  const requestedPages = await openExplorer(page, listedFile(60));

  await jumpTo(page, browserName, "report-60.pdf");

  await expect(row(page, "file-60").getByRole("button").first()).toHaveAttribute(
    "aria-pressed",
    "true",
  );
  await expect(row(page, "file-60")).toBeInViewport();
  await expect(page.locator('[data-file-id] [aria-pressed="true"]')).toHaveCount(1);
  expect(requestedPages).toEqual([1, 2, 3]);
});

test("searching again inside the open folder moves the selection", async ({
  browserName,
  page,
}) => {
  await openExplorer(page, listedFile(20));

  await jumpTo(page, browserName, "report-20.pdf");
  const target = row(page, "file-20").getByRole("button").first();
  await expect(target).toHaveAttribute("aria-pressed", "true");

  await row(page, "file-1").getByRole("button").first().click();
  await expect(target).toHaveAttribute("aria-pressed", "false");

  await jumpTo(page, browserName, "report-20.pdf");
  await expect(target).toHaveAttribute("aria-pressed", "true");
  await expect(row(page, "file-20")).toBeInViewport();
  await expect(page.locator('[data-file-id] [aria-pressed="true"]')).toHaveCount(1);
});

const deletedFile = { ...listedFile(900), deletedAt: "2026-10-02T12:00:00Z" };

test("a deleted file opens in the trash, searched for by name", async ({ browserName, page }) => {
  await openExplorer(page, deletedFile);

  await jumpTo(page, browserName, "report-900.pdf");

  await expect(page).toHaveURL(/\/dashboard\/trash\?search=report-900\.pdf$/u);
  const search = page.getByLabel("Search deleted items");
  await expect(search).toHaveValue("report-900.pdf");
  await expect(page.getByText("report-900.pdf", { exact: true })).toBeVisible();

  await page.getByRole("link", { name: "Trash", exact: true }).click();
  await expect(search).toHaveValue("");
});

test("a deleted folder opens in the trash too", async ({ browserName, page }) => {
  await openExplorer(page, deletedFile);

  await page.keyboard.press(browserName === "webkit" ? "Meta+/" : "Control+/");
  await expect(page.getByRole("dialog")).toBeVisible();
  await page.keyboard.type("is:deleted");
  await page.keyboard.press("Enter");
  await page.keyboard.type("archive");
  await page.getByRole("option").filter({ hasText: deletedFolder.name }).click();

  await expect(page.getByRole("dialog")).toBeHidden();
  await expect(page).toHaveURL(/\/dashboard\/trash\?search=/u);
  await expect(page.getByLabel("Search deleted items")).toHaveValue(deletedFolder.name);
  await expect(page.getByRole("checkbox", { name: deletedFolder.name })).toBeVisible();
});

// A phone gets a history step for the open search, and closing the search goes back over it.
test("the trash still opens on a phone when its page loads slowly", async ({
  browserName,
  page,
}) => {
  await page.setViewportSize({ height: 844, width: 390 });
  await openExplorer(page, deletedFile);
  await page.route(/\/DeletedItems-[^/]+\.js$/u, async (route) => {
    await new Promise((resolve) => {
      setTimeout(resolve, 1000);
    });
    await route.continue();
  });

  await jumpTo(page, browserName, "report-900.pdf");

  await expect(page.getByLabel("Search deleted items")).toHaveValue("report-900.pdf");
});
