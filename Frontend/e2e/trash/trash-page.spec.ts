import { fixture, seed } from "@e2e/helpers/home-dashboard.js";
import { type Page, type Route, expect, test } from "@playwright/test";

const daysAgo = (days: number) => new Date(Date.now() - days * 86_400_000).toISOString();

const trashItem = (id: string, overrides: Record<string, unknown> = {}) => ({
  deletedAt: daysAgo(1),
  directoryCount: 0,
  fileCount: 0,
  id,
  isDirectory: false,
  location: [] as { id: string; isInTrash: boolean; name: string }[],
  name: id,
  restorableUntil: new Date(Date.now() + 29 * 86_400_000 - 60_000).toISOString(),
  size: 2048,
  ...overrides,
});

const deletedAt = daysAgo(1);
const music = { id: "music", isInTrash: false, name: "Music" };
const album = trashItem("Album", {
  deletedAt,
  directoryCount: 1,
  fileCount: 3,
  isDirectory: true,
  location: [music],
});
const inAlbum = [music, { id: "Album", isInTrash: true, name: "Album" }];
const disc = trashItem("Disc 1", {
  deletedAt,
  fileCount: 2,
  isDirectory: true,
  location: inAlbum,
});
const cover = trashItem("cover.jpg", { deletedAt, location: inAlbum });
const song = trashItem("01.flac", {
  deletedAt,
  location: [...inAlbum, { id: "Disc 1", isInTrash: true, name: "Disc 1" }],
});
const note = trashItem("note.txt", { location: [music] });

const listing = (items: unknown[]) => ({
  currentPage: 1,
  hasNext: false,
  hasPrevious: false,
  items,
  pageSize: 25,
  totalCount: items.length,
  totalPages: items.length > 0 ? 1 : 0,
});

const CONTENTS: Record<string, unknown[]> = {
  "/api/trash/directories/Album/contents": [disc, cover],
  "/api/trash/directories/Disc%201/contents": [song],
};

const openTrash = async (page: Page) => {
  const restored: { path: string; body: unknown }[] = [];

  const answer = (route: Route, json: unknown) => route.fulfill({ json });

  await fixture(page, seed(), {}, undefined, async (route) => {
    const { pathname } = new URL(route.request().url());
    const contents = CONTENTS[pathname];

    if (pathname === "/api/trash") {
      await answer(route, listing([album, note]));
      return true;
    }

    if (contents) {
      await answer(route, listing(contents));
      return true;
    }

    if (pathname === "/api/files/restore" || pathname === "/api/directories/restore") {
      restored.push({ body: route.request().postDataJSON(), path: pathname });
      await answer(route, 1);
      return true;
    }

    return false;
  });

  await page.goto("/dashboard/trash");
  await expect(page.getByRole("checkbox", { name: "Album" })).toBeVisible();

  return restored;
};

test("a deleted folder is one row that expands level by level", async ({ page }) => {
  await openTrash(page);

  await expect(page.getByText("3 files, 1 folder")).toBeVisible();
  await expect(page.getByRole("checkbox", { name: "cover.jpg" })).toBeHidden();

  await page.getByRole("button", { name: "Show what's in Album" }).click();
  await expect(page.getByRole("checkbox", { name: "cover.jpg" })).toBeVisible();

  await page.getByRole("button", { name: "Show what's in Disc 1" }).click();
  await expect(page.getByRole("checkbox", { name: "01.flac" })).toBeVisible();
});

test("ticking a folder covers its contents, and a single file inside can be chosen", async ({
  page,
}) => {
  await openTrash(page);
  await page.getByRole("button", { name: "Show what's in Album" }).click();

  const folder = page.getByRole("checkbox", { name: "Album" });
  const file = page.getByRole("checkbox", { name: "cover.jpg" });

  await folder.click();
  await expect(file).toBeChecked();
  await expect(file).toBeDisabled();
  await expect(page.getByText("3 files and 2 folders selected")).toBeVisible();

  await folder.click();
  await file.click();
  await expect(folder).toHaveAttribute("aria-checked", "mixed");
  await expect(page.getByText("1 file selected")).toBeVisible();
});

test("restoring says where an item went and opens the folder", async ({ page }) => {
  const restored = await openTrash(page);

  await page.getByRole("checkbox", { name: "note.txt" }).click();
  await page.getByRole("button", { exact: true, name: "Restore" }).click();

  await expect(page.getByText("It's back in Home / Music.", { exact: true })).toBeVisible();
  expect(restored).toEqual([{ body: { fileIds: ["note.txt"] }, path: "/api/files/restore" }]);

  const folderRequest = page.waitForRequest(
    (request) => new URL(request.url()).pathname === "/api/files/directory/music",
  );
  await page.getByRole("button", { name: "Open folder" }).click();
  await folderRequest;
  await expect(page).toHaveURL(/\/dashboard$/u);
});

test("a partial restore says how many came back", async ({ page }) => {
  await openTrash(page);
  await page.getByRole("button", { name: "Show what's in Album" }).click();

  await page.getByRole("checkbox", { name: "note.txt" }).click();
  await page.getByRole("checkbox", { name: "cover.jpg" }).click();
  await page.getByRole("button", { exact: true, name: "Restore" }).click();

  await expect(page.getByText("Restored 1 of 2 files", { exact: true })).toBeVisible();
  await expect(page.getByText("Restored 2 files", { exact: true })).toBeHidden();
});

test("restoring from inside a deleted folder says the folder still hides it", async ({ page }) => {
  await openTrash(page);
  await page.getByRole("button", { name: "Show what's in Album" }).click();

  await page.getByRole("checkbox", { name: "cover.jpg" }).click();
  await page.getByRole("button", { exact: true, name: "Restore" }).click();

  await expect(
    page.getByText(`It's inside "Album", which is still in the trash.`, { exact: true }),
  ).toBeVisible();
  await expect(page.getByRole("button", { name: "Open folder" })).toBeHidden();
});
