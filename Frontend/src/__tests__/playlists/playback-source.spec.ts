import { beforeEach, describe, expect, it, vi } from "vitest";

import type { MediaFileDto } from "@/api/streaming";

import { streamingApi } from "@/api/streaming";
import {
  findPlaylistItemIndex,
  loadPlaylistAnchorPage,
  sameSource,
} from "@/features/player/source";

vi.mock("@/api/shuffle", () => ({
  SHUFFLE_BATCH_LIMIT: 50,
  httpStatus: (err: unknown) => (err as { status?: number })?.status ?? null,
  isAuthError: () => false,
  shuffleApi: {
    newRequestId: vi.fn(),
    createSession: vi.fn(),
    getSession: vi.fn(),
    deleteSession: vi.fn(),
  },
}));

vi.mock("@/api/streaming", () => ({
  streamingApi: { getFilesForStreaming: vi.fn() },
}));

const filesMock = vi.mocked(streamingApi.getFilesForStreaming);

const makeFile = (fileId: string, itemId?: string): MediaFileDto => ({
  fileId,
  fileName: `${fileId}.mp3`,
  mimeType: "audio/mpeg",
  currentVersionId: "v1",
  duration: 180,
  artist: null,
  album: null,
  title: null,
  genre: null,
  year: null,
  transpilationJobId: `job-${fileId}`,
  playlistItemId: itemId ?? null,
  isVideo: false,
  segmentPrefix: null,
});

const pageOf = (items: MediaFileDto[], currentPage = 1) => ({
  items,
  currentPage,
  pageSize: 50,
  totalCount: items.length,
  totalPages: 1,
  hasPrevious: false,
  hasNext: false,
});

describe("playlist-playback-source", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it("passes the exact file and item anchor for selected-item starts", async () => {
    filesMock.mockResolvedValueOnce(pageOf([]));

    await loadPlaylistAnchorPage("pl-1", "file-a", "item-1");

    expect(filesMock).toHaveBeenCalledWith(
      expect.objectContaining({
        anchorFileId: "file-a",
        anchorPlaylistItemId: "item-1",
        playlistId: "pl-1",
      }),
    );
  });

  it("selects the exact occurrence among intentional duplicates", () => {
    const items = [makeFile("a", "item-1"), makeFile("b", "item-2"), makeFile("a", "item-3")];
    expect(findPlaylistItemIndex(items, "item-1")).toBe(0);
    expect(findPlaylistItemIndex(items, "item-3")).toBe(2);
    expect(findPlaylistItemIndex(items, "missing")).toBe(-1);
  });

  it("compares source descriptors by value", () => {
    expect(
      sameSource({ isVideo: false, playlistId: "p" }, { isVideo: false, playlistId: "p" }),
    ).toBe(true);
    expect(
      sameSource({ isVideo: false, playlistId: "p" }, { isVideo: false, playlistId: null }),
    ).toBe(false);
    expect(sameSource(null, null)).toBe(true);
    expect(sameSource(null, { isVideo: false, playlistId: null })).toBe(false);
  });
});
