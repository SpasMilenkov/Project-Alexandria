import { flushPromises } from "@vue/test-utils";
import { beforeEach, describe, expect, it, vi } from "vitest";

import { streamingApi } from "@/api/streaming";
import { usePlayHistoryEntry } from "@/composables/usePlayHistoryEntry";

const mocks = vi.hoisted(() => ({
  player: {
    activeFile: null as { fileId: string } | null,
    playNow: vi.fn(),
    togglePlay: vi.fn(),
  },
  toast: { error: vi.fn(), warning: vi.fn() },
}));

vi.mock("@/stores/stream-player", () => ({ usePlayerStore: () => mocks.player }));

vi.mock("@/composables/useAppToast", () => ({ useAppToast: () => mocks.toast }));

const entry = (fileId: string) => ({ id: `row-${fileId}`, fileId, title: fileId }) as never;

/** Holds every file request open so a test decides the order of the answers. */
const holdRequests = () => {
  const requests = new Map<string, PromiseWithResolvers<never>>();
  vi.spyOn(streamingApi, "getStreamingFile").mockImplementation((fileId) => {
    const request = Promise.withResolvers<never>();
    requests.set(fileId, request);

    return request.promise;
  });

  return {
    answer: async (fileId: string) => {
      requests.get(fileId)!.resolve({ fileId } as never);
      await flushPromises();
    },
    fail: async (fileId: string) => {
      requests.get(fileId)!.reject(new Error("offline"));
      await flushPromises();
    },
  };
};

describe("playing from the history", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.player.activeFile = null;
  });

  it("plays the row pressed last, whichever file arrives first", async () => {
    const { answer } = holdRequests();
    const { play, startingId } = usePlayHistoryEntry();

    void play(entry("a"));
    void play(entry("b"));
    expect(startingId.value).toBe("row-b");

    await answer("b");
    await answer("a");
    expect(mocks.player.playNow).toHaveBeenCalledExactlyOnceWith([{ fileId: "b" }]);
    expect(startingId.value).toBeNull();
  });

  it("keeps quiet when a row that is no longer wanted fails", async () => {
    const { answer, fail } = holdRequests();
    const { play, startingId } = usePlayHistoryEntry();

    void play(entry("a"));
    void play(entry("b"));

    await fail("a");
    expect(mocks.toast.error).not.toHaveBeenCalled();
    expect(startingId.value).toBe("row-b");

    await answer("b");
    expect(mocks.player.playNow).toHaveBeenCalledExactlyOnceWith([{ fileId: "b" }]);
  });

  it("stays with the current song when that is pressed last", async () => {
    const { answer } = holdRequests();
    const { play } = usePlayHistoryEntry();
    mocks.player.activeFile = { fileId: "current" };

    void play(entry("a"));
    void play(entry("current"));
    await answer("a");

    expect(mocks.player.togglePlay).toHaveBeenCalledOnce();
    expect(mocks.player.playNow).not.toHaveBeenCalled();
  });
});
