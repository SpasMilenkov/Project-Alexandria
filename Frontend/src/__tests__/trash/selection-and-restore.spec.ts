import { describe, expect, it } from "vitest";

import type { RestoredItem, TrashItem, TrashPathPart } from "@/api/trash";

import { useTrashSelection } from "@/composables/useTrashSelection";
import { shortLocation } from "@/features/trash/presentation";
import {
  type RestoredPair,
  describeWhereRestored,
  folderToOpen,
  restoredTitle,
  splitRestored,
} from "@/features/trash/restored";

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
  const song = item("song.flac", { location: [part("Music"), part("ATLUS")] });

  const cameBack = (before: TrashItem, overrides: Partial<RestoredItem> = {}): RestoredPair => ({
    after: {
      id: before.id,
      isDirectory: before.isDirectory,
      location: before.location.map(({ id, name }) => ({ id, name })),
      name: before.name,
      ...overrides,
    },
    before,
  });

  it("names the place an item went back to and opens it", () => {
    const pairs = [cameBack(song)];

    expect(restoredTitle(pairs)).toBe('Restored "song.flac"');
    expect(describeWhereRestored(pairs)).toBe("Moved back to Home / Music / ATLUS.");
    expect(folderToOpen(pairs)).toEqual({ directoryId: "ATLUS" });
  });

  it("says when an item came back under another name", () => {
    const pairs = [cameBack(song, { name: "song (2).flac" })];

    expect(restoredTitle(pairs)).toBe('Restored "song.flac" as "song (2).flac"');
    expect(describeWhereRestored(pairs)).toBe(
      "The original name is already in use. Moved back to Home / Music / ATLUS.",
    );
  });

  it("says when the folder above came back only to hold the item", () => {
    const pairs = [cameBack(cover, { location: [{ id: "Album", name: "Album (2)" }] })];

    expect(describeWhereRestored(pairs)).toBe(
      "Moved back to Home / Album (2). Its folder was also restored, without its other contents.",
    );
    expect(folderToOpen(pairs)).toEqual({ directoryId: "Album" });
  });

  it("doesn't explain a folder that was chosen as well", () => {
    const pairs = [cameBack(album), cameBack(deletedEarlier, { name: "old (2).txt" })];

    expect(describeWhereRestored(pairs)).toBe(
      "Moved back to their original folders. 1 item was renamed because its name is already in use.",
    );
  });

  it("opens Home for items that share it, and nothing for items from different folders", () => {
    const home = [cameBack(item("a.txt")), cameBack(item("c.txt"))];
    const other = cameBack(item("b.txt", { location: [part("Bills")] }));

    expect(folderToOpen(home)).toEqual({ directoryId: null });
    expect(folderToOpen([home[0], other])).toBeNull();
  });

  it("tells what came back from what didn't", () => {
    const { missing, pairs } = splitRestored([album, song], [cameBack(song).after]);

    expect(pairs.map(({ before }) => before.id)).toEqual(["song.flac"]);
    expect(missing).toEqual([album]);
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
