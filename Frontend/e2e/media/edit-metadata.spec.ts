import { fixture, seed } from "@e2e/helpers/home-dashboard.js";
import { media } from "@e2e/helpers/media-overview.js";
import { type Page, expect, test } from "@playwright/test";

interface MetadataEdit {
  fileIds: string[];
  artist?: string;
  album?: string;
  title?: string;
}

const PAGE_SIZE = 50;

const openMusic = async (page: Page, songCount = 3, beforeSave = () => Promise.resolve()) => {
  const edits: MetadataEdit[] = [];

  await page.setViewportSize({ width: 1440, height: 1000 });
  await fixture(page, seed(), {}, undefined, async (route) => {
    const url = new URL(route.request().url());
    const path = url.pathname;

    if (path === "/api/streaming/files") {
      const currentPage = Number(url.searchParams.get("page"));
      const songs = Array.from({ length: songCount }, (_, index) => media(false, index));

      await route.fulfill({
        json: {
          currentPage,
          items: songs.slice((currentPage - 1) * PAGE_SIZE, currentPage * PAGE_SIZE),
          pageSize: PAGE_SIZE,
          totalCount: songCount,
          totalPages: Math.ceil(songCount / PAGE_SIZE),
        },
      });

      return true;
    }

    if (path === "/api/files/metadata/bulk") {
      const edit = route.request().postDataJSON() as MetadataEdit;

      edits.push(edit);
      await beforeSave();
      await route.fulfill({
        json: {
          results: edit.fileIds.map((fileId) => ({ error: null, fileId, success: true })),
        },
      });

      return true;
    }

    return false;
  });

  await page.goto("/streaming/music");

  return edits;
};

const song = (page: Page, number: number) =>
  page.getByRole("button", { exact: true, name: `Play Song ${number}` }).first();

// The end of the list moves down when another page arrives, so one scroll may not reach it.
const scrollToSong = (page: Page, number: number, distance: number) =>
  expect(async () => {
    await page.mouse.wheel(0, distance);
    await expect(song(page, number)).toBeInViewport({ timeout: 500 });
  }).toPass();

test("right-clicking a song edits only that song", async ({ page }) => {
  const edits = await openMusic(page);

  await song(page, 2).click({ button: "right" });
  await page.getByRole("menuitem", { name: "Edit metadata…" }).click();

  const drawer = page.getByRole("dialog", { name: "Edit metadata" });
  await expect(drawer).toContainText("Song 2");
  await expect(drawer.getByLabel("Artist")).toHaveValue("The Alexandria Sessions");

  await drawer.getByLabel("Artist").fill("New Artist");
  await drawer.getByRole("button", { name: "Apply" }).click();
  await expect(drawer).toBeHidden();

  expect(edits).toEqual([{ artist: "New Artist", fileIds: ["audio-1"] }]);

  // The menu and the drawer both lock the page while open, so check it is usable again.
  await song(page, 1).click({ button: "right" });
  await expect(page.getByRole("menuitem", { name: "Edit metadata…" })).toBeVisible();
});

test("right-clicking a selected song edits the whole selection", async ({ page }) => {
  const edits = await openMusic(page);

  await page.getByRole("button", { name: "Select files" }).click();
  await page.getByRole("button", { name: "Select all loaded" }).click();
  await page.getByText("Song 2", { exact: true }).first().click({ button: "right" });
  await page.getByRole("menuitem", { name: "Edit metadata of 3 songs…" }).click();

  const drawer = page.getByRole("dialog", { name: "Edit metadata" });
  await expect(drawer).toContainText("3 songs");

  await drawer.getByLabel("Album").fill("Shared Album");
  await expect(drawer).toContainText("Changes the album of 3 songs.");
  await drawer.getByRole("button", { name: "Apply" }).click();
  await expect(drawer).toBeHidden();

  expect(edits).toEqual([{ album: "Shared Album", fileIds: ["audio-0", "audio-1", "audio-2"] }]);
  await expect(page.getByRole("button", { name: "Select files" })).toBeVisible();
});

test("a slow save keeps the drawer open for the song opened after it", async ({ page }) => {
  let finishSave = () => {};
  const saveHeld = new Promise<void>((resolve) => {
    finishSave = resolve;
  });

  await openMusic(page, 3, () => saveHeld);

  await song(page, 1).click({ button: "right" });
  await page.getByRole("menuitem", { name: "Edit metadata…" }).click();

  const drawer = page.getByRole("dialog", { name: "Edit metadata" });
  await drawer.getByLabel("Artist").fill("New Artist");
  await drawer.getByRole("button", { name: "Apply" }).click();
  await page.keyboard.press("Escape");
  await expect(drawer).toBeHidden();

  await song(page, 2).click({ button: "right" });
  await page.getByRole("menuitem", { name: "Edit metadata…" }).click();
  await drawer.getByLabel("Album").fill("Half typed");

  finishSave();
  await expect(page.getByText("Updated 1 track", { exact: true })).toBeVisible();

  await expect(drawer).toContainText("Song 2");
  await expect(drawer.getByLabel("Album")).toHaveValue("Half typed");
});

// Only the last loaded page is fetched again after an edit, so earlier rows depend on the list
// taking the change itself.
test("an edited song shows its new details after more pages were loaded", async ({ page }) => {
  await openMusic(page, 60);

  await song(page, 2).hover();
  await scrollToSong(page, 60, 10_000);
  await scrollToSong(page, 2, -10_000);

  await song(page, 2).click({ button: "right" });
  await page.getByRole("menuitem", { name: "Edit metadata…" }).click();

  const drawer = page.getByRole("dialog", { name: "Edit metadata" });
  await drawer.getByLabel("Artist").fill("New Artist");
  await drawer.getByRole("button", { name: "Apply" }).click();
  await expect(drawer).toBeHidden();

  await expect(song(page, 2)).toContainText("New Artist");
  await expect(song(page, 1)).toContainText("The Alexandria Sessions");
});
