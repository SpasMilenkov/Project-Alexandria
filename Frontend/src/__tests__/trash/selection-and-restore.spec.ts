import { describe, expect, it } from "vitest";

import type { TrashItem, TrashPathPart } from "@/api/trash";

import { useTrashSelection } from "@/composables/useTrashSelection";
import { shortLocation } from "@/features/trash/presentation";
import { describeWhereRestored, folderToOpen } from "@/features/trash/restored";

const TOGETHER = "2026-12-27T10:00:00Z";
const EARLIER = "2026-12-20T10:00:00Z";

const part = (name: string, isInTrash = false): TrashPathPart => ({ id: name, isInTrash, name });

const item = (name: string, overrides: Partial<TrashItem> = {}): TrashItem => ({
  deletedAt: TOGETHER,
  directoryCount: 0,
  fileCount: 0,
  id: name,
  isDirectory: false,
  location: [],
  name,
  restorableUntil: "2027-01-26T10:00:00Z",
  size: 10,
  ...overrides,
});

const album = item("Album", { fileCount: 2, isDirectory: true, size: 100 });
const cover = item("cover.jpg", { location: [part("Album", true)] });
const deletedEarlier = item("old.txt", { deletedAt: EARLIER, location: [part("Album", true)] });

describe("trash selection", () => {
  it("a ticked folder includes what was deleted with it, not what was deleted earlier", () => {
    const selection = useTrashSelection();
    selection.toggle(album);

    expect(selection.stateOf(cover)).toBe("checked");
    expect(selection.isIncluded(cover)).toBe(true);
    expect(selection.stateOf(deletedEarlier)).toBe("unchecked");
  });

  it("ticking a folder replaces the items ticked inside it", () => {
    const selection = useTrashSelection();
    selection.toggle(cover);
    expect(selection.stateOf(album)).toBe("mixed");

    selection.toggle(album);

    expect(selection.items.value.map((selected) => selected.id)).toEqual(["Album"]);
    expect(selection.totals.value).toEqual({ directories: 1, files: 2, size: 100 });
  });

  it("an item covered by a ticked folder can't be ticked on its own", () => {
    const selection = useTrashSelection();
    selection.select(album);
    selection.select(cover);

    expect(selection.items.value).toHaveLength(1);
  });
});

describe("after restoring", () => {
  it("names the place an item went back to and opens it", () => {
    const song = item("song.flac", { location: [part("Music"), part("ATLUS")] });

    expect(describeWhereRestored([song])).toBe("It's back in Home / Music / ATLUS.");
    expect(folderToOpen([song])).toEqual({ directoryId: "ATLUS" });
  });

  it("says when an item is still inside a deleted folder", () => {
    expect(describeWhereRestored([cover])).toBe(
      `It's inside "Album", which is still in the trash.`,
    );
    expect(folderToOpen([cover])).toBeNull();
  });

  it("doesn't warn about a folder that was restored in the same go", () => {
    expect(describeWhereRestored([album, deletedEarlier])).toBe("Everything is back where it was.");
  });

  it("opens Home for items that share it, and nothing for items from different folders", () => {
    const other = item("b.txt", { location: [part("Bills")] });

    expect(folderToOpen([item("a.txt"), item("c.txt")])).toEqual({ directoryId: null });
    expect(folderToOpen([item("a.txt"), other])).toBeNull();
  });
});

describe("a long location", () => {
  it("keeps the last folder and every deleted one", () => {
    const names = shortLocation([part("a"), part("b"), part("c", true), part("d"), part("e")]).map(
      (entry) => entry?.name ?? null,
    );

    expect(names).toEqual([null, "c", null, "e"]);
  });
});
