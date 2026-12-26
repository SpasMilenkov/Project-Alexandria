import { fixture, seed } from "@e2e/helpers/home-dashboard.js";
import { type Locator, type Page, expect, test } from "@playwright/test";

const pinned = (page: Page) => page.getByRole("navigation", { name: "Pinned pages", exact: true });
const library = (page: Page) =>
  page.getByRole("navigation", { name: "Library navigation", exact: true });

const link = (area: Locator, name: string) => area.getByRole("link", { name, exact: true });

const open = async (page: Page) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  const server = await fixture(page, seed());
  await page.goto("/home");
  await expect(link(library(page), "Notes")).toBeVisible();

  return server;
};

const pin = async (page: Page, area: Locator, name: string) => {
  await link(area, name).hover();
  await area.getByRole("button", { name: `Pin ${name}`, exact: true }).click();
  await expect(link(pinned(page), name)).toBeVisible();
};

const pinThree = async (page: Page) => {
  for (const name of ["Notes", "Photos", "Tags"]) await pin(page, library(page), name);
};

const order = (page: Page) => pinned(page).getByRole("link").allInnerTexts();

const drag = async (page: Page, name: string, to: { x: number; y: number }) => {
  const from = (await link(pinned(page), name).boundingBox())!;
  await page.mouse.move(from.x + 40, from.y + from.height / 2);
  await page.mouse.down();
  await page.mouse.move(to.x, to.y, { steps: 10 });
};

test("a pinned page moves to the top and back", async ({ page }) => {
  const server = await open(page);
  await expect(pinned(page)).toHaveCount(0);

  await pin(page, library(page), "Notes");
  await expect(link(library(page), "Notes")).toHaveCount(0);
  await expect.poll(() => server.pinnedPages).toEqual(["/notes"]);

  await page.reload();
  await link(pinned(page), "Notes").click();
  await expect(page).toHaveURL(/\/notes$/u);
  await expect(link(pinned(page), "Notes")).toHaveAttribute("aria-current", "page");

  await pinned(page).getByRole("button", { name: "Unpin Notes", exact: true }).click();
  await expect(pinned(page)).toHaveCount(0);
  await expect(link(library(page), "Notes")).toBeVisible();
  await expect.poll(() => server.pinnedPages).toEqual([]);
});

test("pins from another device show up", async ({ page }) => {
  const server = await open(page);
  server.pinnedPages = ["/dashboard/tags", "/notes"];
  await page.reload();
  await expect.poll(() => order(page)).toEqual(["Tags", "Notes"]);
});

test("dragging reorders pins without opening the page", async ({ page }) => {
  const server = await open(page);
  await pinThree(page);

  const first = (await link(pinned(page), "Notes").boundingBox())!;
  await drag(page, "Tags", { x: first.x + 40, y: first.y + 4 });
  await expect(pinned(page).locator("[data-drop-line]")).toHaveCount(1);
  await page.mouse.up();
  await expect.poll(() => order(page)).toEqual(["Tags", "Notes", "Photos"]);

  const last = (await link(pinned(page), "Photos").boundingBox())!;
  await drag(page, "Tags", { x: last.x + 40, y: last.y + last.height + 12 });
  await page.mouse.up();
  await expect.poll(() => order(page)).toEqual(["Notes", "Photos", "Tags"]);

  await drag(page, "Tags", { x: first.x + 40, y: first.y + 4 });
  await page.keyboard.press("Escape");
  await page.mouse.up();
  await expect.poll(() => order(page)).toEqual(["Notes", "Photos", "Tags"]);
  await expect(page).toHaveURL(/\/home$/u);
  await expect.poll(() => server.pinnedPages).toEqual(["/notes", "/gallery", "/dashboard/tags"]);

  await page.reload();
  await expect.poll(() => order(page)).toEqual(["Notes", "Photos", "Tags"]);
  await link(pinned(page), "Photos").click();
  await expect(page).toHaveURL(/\/gallery$/u);
});

test("the keyboard pins, reorders and unpins", async ({ page }) => {
  await open(page);
  await pinThree(page);

  await link(pinned(page), "Tags").focus();
  await page.keyboard.press("Alt+ArrowUp");
  await expect.poll(() => order(page)).toEqual(["Notes", "Tags", "Photos"]);
  await expect(link(pinned(page), "Tags")).toBeFocused();

  await page.keyboard.press("Tab");
  await expect(pinned(page).getByRole("button", { name: "Unpin Tags" })).toBeFocused();
  await page.keyboard.press("Enter");
  await expect.poll(() => order(page)).toEqual(["Notes", "Photos"]);
  await expect(library(page).getByRole("button", { name: "Pin Tags" })).toBeFocused();
});

test("the pinned section closes, keeps the current page, and opens for a new pin", async ({
  page,
}) => {
  await open(page);
  await pinThree(page);
  await link(pinned(page), "Notes").click();
  await expect(page).toHaveURL(/\/notes$/u);

  const header = page.getByRole("button", { name: "Pinned", exact: true });
  const current = page.getByRole("navigation", { name: "Current pinned page", exact: true });
  await header.click();
  await expect(header).toHaveAttribute("aria-expanded", "false");
  await expect(pinned(page)).toHaveCount(0);
  await expect(current.getByRole("link")).toHaveText(["Notes"]);

  await page.reload();
  await expect(header).toHaveAttribute("aria-expanded", "false");

  await pin(page, library(page), "Files");
  await expect(header).toHaveAttribute("aria-expanded", "true");
  await expect(current).toHaveCount(0);
  await expect.poll(() => order(page)).toEqual(["Notes", "Photos", "Tags", "Files"]);
});

test("the library closes and stays closed", async ({ page }) => {
  await open(page);
  const header = page.getByRole("button", { name: "Library", exact: true });
  const current = page.getByRole("navigation", { name: "Current Library page", exact: true });
  await header.click();
  await expect(library(page)).toHaveCount(0);
  await expect(current.getByRole("link")).toHaveText(["Home"]);

  await page.reload();
  await expect(header).toHaveAttribute("aria-expanded", "false");
  await expect(current.getByRole("link")).toHaveText(["Home"]);

  await header.click();
  await expect(link(library(page), "Notes")).toBeVisible();
});

test("a single pin cannot be closed away", async ({ page }) => {
  await open(page);
  const header = page.getByRole("button", { name: "Pinned", exact: true });
  await pin(page, library(page), "Notes");
  await expect(header).toHaveCount(0);

  await pin(page, library(page), "Photos");
  await link(pinned(page), "Notes").click();
  await header.click();
  await expect(pinned(page)).toHaveCount(0);

  await page.getByRole("button", { name: "Unpin Notes", exact: true }).click();
  await expect.poll(() => order(page)).toEqual(["Photos"]);
  await expect(header).toHaveCount(0);
});

test("unpinning opens the section the page goes back to", async ({ page }) => {
  await open(page);
  const media = page.getByRole("navigation", { name: "Media navigation", exact: true });
  await pin(page, media, "Music");
  const header = page.getByRole("button", { name: "Media", exact: true });
  await header.click();
  await expect(header).toHaveAttribute("aria-expanded", "false");

  await link(pinned(page), "Music").focus();
  await page.keyboard.press("Tab");
  await page.keyboard.press("Enter");
  await expect(header).toHaveAttribute("aria-expanded", "true");
  await expect(media.getByRole("button", { name: "Pin Music", exact: true })).toBeFocused();
});

test("a pin that cannot be saved goes back and keeps the keyboard focus", async ({ page }) => {
  await open(page);
  await page.route("**/api/settings/sidebar", async (route) => {
    await route.fulfill({ status: 503, json: {} });
  });

  await link(library(page), "Notes").focus();
  await page.keyboard.press("Tab");
  await page.keyboard.press("Enter");
  await expect(page.getByText("Couldn't save your pinned pages").first()).toBeVisible();
  await expect(pinned(page)).toHaveCount(0);
  await expect(library(page).getByRole("button", { name: "Pin Notes" })).toBeFocused();
});

test("pins stay reachable in the collapsed sidebar", async ({ page }) => {
  await open(page);
  await pinThree(page);
  await page.getByRole("button", { name: "Collapse sidebar", exact: true }).click();
  await expect(pinned(page).getByRole("link")).toHaveCount(3);
  await expect(page.getByRole("button", { name: /^(?:Unpin|Pin) /u })).toHaveCount(0);
});

test("pins lead the phone menu", async ({ page }) => {
  await open(page);
  await pinThree(page);
  await page.setViewportSize({ width: 390, height: 844 });
  await page.getByRole("button", { name: "Open sidebar", exact: true }).click();
  await expect(pinned(page).getByRole("button")).toHaveText(["Notes", "Photos", "Tags"]);
  await expect(library(page).getByRole("button", { name: "Notes" })).toHaveCount(0);
});
