import { PiniaColada, useQuery } from "@pinia/colada";
import { PiniaColadaRetry } from "@pinia/colada-plugin-retry";
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia } from "pinia";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { defineComponent } from "vue";

import { ApiError } from "@/api/errors";
import { fileApi } from "@/api/file";
import { getFile, getPreviewByVersion } from "@/queries/files";
import { shouldRetryQuery } from "@/queries/retry";

const httpError = (status: number) => new ApiError("Request failed", { kind: "http", status });

const mountQuery = (setup: () => unknown) =>
  mount(defineComponent({ render: () => null, setup: () => void setup() }), {
    global: {
      plugins: [
        createPinia(),
        [PiniaColada, { plugins: [PiniaColadaRetry({ delay: 10, retry: shouldRetryQuery })] }],
      ],
    },
  });

describe("query retries", () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.spyOn(console, "error").mockImplementation(() => undefined);
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  const settle = async () => {
    await flushPromises();
    await vi.advanceTimersByTimeAsync(1000);
    await flushPromises();
  };

  it.each([
    [403, 1],
    [404, 1],
    [401, 4],
    [429, 4],
    [503, 4],
  ])("sends a file request that fails with %i %i time(s)", async (status, calls) => {
    const request = vi.spyOn(fileApi, "getFile").mockRejectedValue(httpError(status));
    const wrapper = mountQuery(() => useQuery(() => getFile("file")));

    await settle();

    expect(request).toHaveBeenCalledTimes(calls);
    wrapper.unmount();
  });

  it("retries when the server can't be reached", async () => {
    const request = vi
      .spyOn(fileApi, "getFile")
      .mockRejectedValue(new ApiError("Unreachable", { kind: "network" }));
    const wrapper = mountQuery(() => useQuery(() => getFile("file")));

    await settle();

    expect(request).toHaveBeenCalledTimes(4);
    wrapper.unmount();
  });

  it("keeps asking for a preview that answers 404 until the worker has made it", async () => {
    const preview = { archivePreview: null, previewUrl: "/preview.webp", textPreview: null };
    const request = vi
      .spyOn(fileApi, "getPreviewByVersion")
      .mockRejectedValueOnce(httpError(404))
      .mockRejectedValueOnce(httpError(404))
      .mockResolvedValue(preview);
    let query: ReturnType<typeof useQuery> | undefined = undefined;
    const wrapper = mountQuery(() => {
      query = useQuery(() =>
        getPreviewByVersion({ fileId: "file", mimeType: "image/png", versionId: "version" }),
      );
    });

    await settle();

    expect(request).toHaveBeenCalledTimes(3);
    expect(query!.data.value).toEqual(preview);
    wrapper.unmount();
  });
});
