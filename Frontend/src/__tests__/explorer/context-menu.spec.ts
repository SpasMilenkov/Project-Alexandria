import { beforeEach, describe, expect, it, vi } from "vitest";

import type { DirectorySummaryDto } from "@/api/directory";
import type { FileResult } from "@/api/file";

import { DirectorySystemKind } from "@/enums/directory-system-kind";
import {
  type ExplorerMenuActions,
  type ExplorerMenuSnapshot,
  buildExplorerMenuItems,
  resolveContextMenuTarget,
} from "@/features/explorer/context-menu";

const makeFile = (fileId: string): FileResult => ({
  createdAt: "2026-01-01T00:00:00.000Z",
  currentVersion: {
    id: "v1",
    isDeleted: false,
    isEncrypted: false,
    mimeType: "text/plain",
    size: 1024,
    versionNumber: 1,
  },
  deletedAt: null,
  directoryId: null,
  fileId,
  fileName: `${fileId}.txt`,
  isStarred: false,
  mimeType: "text/plain",
  owner: { email: "owner@test.com", id: "owner", name: "Owner" },
  tags: [],
  updatedAt: null,
});

const makeDir = (id: string): DirectorySummaryDto => ({
  createdAt: "2026-01-01T00:00:00.000Z",
  id,
  isStarred: false,
  name: `Dir ${id}`,
  ownerUserDto: { email: "owner@test.com", id: "owner", name: "Owner" },
  parentId: "root",
  updatedAt: "2026-01-02T00:00:00.000Z",
});

const spies = {
  addToPlaylist: vi.fn(),
  copySelection: vi.fn(),
  createDirectory: vi.fn(),
  deleteSelection: vi.fn(),
  downloadDirectory: vi.fn(),
  downloadFile: vi.fn(),
  favoriteDirectory: vi.fn(),
  favoriteFile: vi.fn(),
  favoriteSelection: vi.fn(),
  isFavoritePending: vi.fn(() => false),
  moveSelection: vi.fn(),
  openAutomation: vi.fn(),
  openDirectory: vi.fn(),
  openDirectoryDetails: vi.fn(),
  openFileDetails: vi.fn(),
  refresh: vi.fn(),
  renameDirectory: vi.fn(),
  renameFile: vi.fn(),
  shareFile: vi.fn(),
  uploadArchive: vi.fn(),
  uploadDirectory: vi.fn(),
  uploadFile: vi.fn(),
};

const makeActions = (): ExplorerMenuActions => ({ ...spies });

const fileSnapshot = (fileId = "f1", totalCount = 1): ExplorerMenuSnapshot => ({
  canAddToPlaylist: false,
  directoryIds: [],
  fileIds: [fileId],
  isAllStarred: false,
  kind: "file",
  targetDirectory: null,
  targetFile: makeFile(fileId),
  totalCount,
});

const dirSnapshot = (id = "d1", totalCount = 1): ExplorerMenuSnapshot => ({
  canAddToPlaylist: false,
  directoryIds: [id],
  fileIds: [],
  isAllStarred: false,
  kind: "directory",
  targetDirectory: makeDir(id),
  targetFile: null,
  totalCount,
});

const backgroundSnapshot = (): ExplorerMenuSnapshot => ({
  canAddToPlaylist: false,
  directoryIds: [],
  fileIds: [],
  isAllStarred: false,
  kind: "background",
  targetDirectory: null,
  targetFile: null,
  totalCount: 0,
});

const flatten = (groups: ReturnType<typeof buildExplorerMenuItems>) => groups.flat();

const labels = (groups: ReturnType<typeof buildExplorerMenuItems>) =>
  flatten(groups).map((item) => (item as { label?: string }).label);

const findItem = (groups: ReturnType<typeof buildExplorerMenuItems>, label: string) =>
  flatten(groups).find((item) => (item as { label?: string }).label === label) as {
    onSelect?: () => void;
  };

describe("buildExplorerMenuItems", () => {
  beforeEach(() => {
    Object.values(spies).forEach((spy) => spy.mockReset());
  });

  it("builds the background menu", () => {
    const actions = makeActions();
    const items = buildExplorerMenuItems(backgroundSnapshot(), actions);
    expect(labels(items)).toEqual([
      "Upload File",
      "Upload Folder",
      "Upload Archive",
      "New Folder",
      "Refresh",
    ]);
    findItem(items, "Upload File").onSelect?.();
    expect(spies.uploadFile).toHaveBeenCalledTimes(1);
    findItem(items, "Refresh").onSelect?.();
    expect(spies.refresh).toHaveBeenCalledTimes(1);
  });

  it("builds the single-file menu with shortcut hints", () => {
    const actions = makeActions();
    const items = buildExplorerMenuItems(fileSnapshot(), actions);
    expect(labels(items)).toEqual([
      "View details",
      "Download",
      "Add to favorites",
      "Rename",
      "Move to…",
      "Copy to…",
      "Share",
      "Delete",
    ]);
    const details = flatten(items).find(
      (item) => (item as { label?: string }).label === "View details",
    ) as { kbds?: unknown[] };
    expect(details.kbds).toEqual([{ value: "alt" }, { value: "enter" }]);

    findItem(items, "View details").onSelect?.();
    expect(spies.openFileDetails).toHaveBeenCalledWith(makeFile("f1"));
    findItem(items, "Rename").onSelect?.();
    expect(spies.renameFile).toHaveBeenCalledWith("f1", "f1.txt");
    findItem(items, "Share").onSelect?.();
    expect(spies.shareFile).toHaveBeenCalledWith("f1", "f1.txt");
    findItem(items, "Download").onSelect?.();
    expect(spies.downloadFile).toHaveBeenCalledTimes(1);
    findItem(items, "Delete").onSelect?.();
    expect(spies.deleteSelection).toHaveBeenCalledTimes(1);
  });

  it("builds the multi-file menu with selection counts", () => {
    const actions = makeActions();
    const items = buildExplorerMenuItems(fileSnapshot("f1", 3), actions);
    expect(labels(items)).toContain("3 items selected");
    expect(labels(items)).toContain("Download all");
    expect(labels(items)).toContain("Delete 3 items");
    expect(labels(items)).not.toContain("View details");
    findItem(items, "Download all").onSelect?.();
    expect(spies.downloadFile).toHaveBeenCalledTimes(1);
  });

  it("builds the single-directory menu", () => {
    const actions = makeActions();
    const items = buildExplorerMenuItems(dirSnapshot(), actions);
    expect(labels(items)).toEqual([
      "View details",
      "Open",
      "Add to favorites",
      "Rename",
      "Automation…",
      "Move to…",
      "Copy to…",
      "Download",
      "Delete",
    ]);
    findItem(items, "View details").onSelect?.();
    expect(spies.openDirectoryDetails).toHaveBeenCalledWith(makeDir("d1"));
    findItem(items, "Open").onSelect?.();
    expect(spies.openDirectory).toHaveBeenCalledWith("d1");
    findItem(items, "Rename").onSelect?.();
    expect(spies.renameDirectory).toHaveBeenCalledWith("d1");
    findItem(items, "Automation…").onSelect?.();
    expect(spies.openAutomation).toHaveBeenCalledWith(makeDir("d1"));
  });

  it("builds the multi-directory menu without details", () => {
    const actions = makeActions();
    const items = buildExplorerMenuItems(dirSnapshot("d1", 2), actions);
    expect(labels(items)).toEqual([
      "Move 2 items to…",
      "Copy 2 items to…",
      "Download 2 items",
      "Add 2 items to favorites",
      "Delete 2 items",
    ]);
    findItem(items, "Download 2 items").onSelect?.();
    expect(spies.downloadDirectory).toHaveBeenCalledTimes(1);
  });

  it("dispatches the favorite action with the captured directory", () => {
    const snapshot = dirSnapshot();
    const items = buildExplorerMenuItems(snapshot, makeActions());

    findItem(items, "Add to favorites").onSelect?.();

    expect(spies.favoriteDirectory).toHaveBeenCalledWith(snapshot.targetDirectory);
  });

  it("offers removal for favorite folders and disables the action while saving", () => {
    const snapshot = dirSnapshot();
    snapshot.targetDirectory!.isStarred = true;
    spies.isFavoritePending.mockReturnValue(true);

    const items = flatten(buildExplorerMenuItems(snapshot, makeActions()));
    const action = items.find((item) => item.label === "Remove from favorites");

    expect(action).toMatchObject({ disabled: true, icon: "i-lucide-star-off" });
  });

  it("keeps the Notes folder in place: it can't be renamed, moved or deleted", () => {
    const snapshot = dirSnapshot();
    snapshot.targetDirectory!.systemKind = DirectorySystemKind.Notes;

    const items = flatten(buildExplorerMenuItems(snapshot, makeActions()));
    const disabledOf = (label: string) => items.find((item) => item.label === label)?.disabled;

    expect(disabledOf("Move to…")).toBe(true);
    expect(disabledOf("Delete")).toBe(true);
    expect(disabledOf("Rename")).toBe(true);
    expect(disabledOf("Copy to…")).toBe(false);
  });

  it.each([
    ["one file", fileSnapshot()],
    ["several files", fileSnapshot("f1", 3)],
    ["one folder", dirSnapshot()],
    ["several folders", dirSnapshot("d1", 2)],
  ])("offers playlists for %s only when the selection can hold songs", (_name, snapshot) => {
    const label = "Add to playlist…";
    expect(labels(buildExplorerMenuItems(snapshot, makeActions()))).not.toContain(label);

    const items = buildExplorerMenuItems({ ...snapshot, canAddToPlaylist: true }, makeActions());
    findItem(items, label).onSelect?.();

    expect(spies.addToPlaylist).toHaveBeenCalledTimes(1);
  });

  it("freezes actions to the opening snapshot", () => {
    const actions = makeActions();
    const first = buildExplorerMenuItems(fileSnapshot("f1"), actions);
    buildExplorerMenuItems(fileSnapshot("f9"), actions);
    findItem(first, "View details").onSelect?.();
    expect(spies.openFileDetails).toHaveBeenCalledWith(makeFile("f1"));
  });
});

describe("resolveContextMenuTarget", () => {
  it("resolves nested row content to the file row", () => {
    const row = document.createElement("div");
    row.setAttribute("data-file-id", "f1");
    const button = document.createElement("button");
    const icon = document.createElement("span");
    button.appendChild(icon);
    row.appendChild(button);
    document.body.appendChild(row);

    const resolved = resolveContextMenuTarget(icon);
    expect(resolved).toEqual({ id: "f1", kind: "file", row });
    row.remove();
  });

  it("resolves inline SVG icon hits to the file row", () => {
    const row = document.createElement("div");
    row.setAttribute("data-file-id", "f1");
    const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    const path = document.createElementNS("http://www.w3.org/2000/svg", "path");
    svg.appendChild(path);
    row.appendChild(svg);
    document.body.appendChild(row);

    expect(resolveContextMenuTarget(path)).toEqual({ id: "f1", kind: "file", row });
    row.remove();
  });

  it("resolves directory rows", () => {
    const row = document.createElement("div");
    row.setAttribute("data-dir-id", "d1");
    document.body.appendChild(row);
    expect(resolveContextMenuTarget(row)).toEqual({ id: "d1", kind: "directory", row });
    row.remove();
  });

  it("falls back to background outside rows", () => {
    const empty = document.createElement("div");
    document.body.appendChild(empty);
    expect(resolveContextMenuTarget(empty)).toEqual({ id: null, kind: "background", row: null });
    expect(resolveContextMenuTarget(null)).toEqual({ id: null, kind: "background", row: null });
    empty.remove();
  });
});
