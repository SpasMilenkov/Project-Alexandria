import { PiniaColada, useQueryCache } from "@pinia/colada";
import { createPinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { createApp, defineComponent } from "vue";

import { directoryApi } from "@/api/directory";
import { fileApi } from "@/api/file";
import { restoreFromAudit } from "@/mutations/activity";
import { deleteDirectory, restoreDirectories } from "@/mutations/directories";
import { deleteFiles, deleteVersion, restoreFileVersion, restoreFiles } from "@/mutations/files";
import { PLAYLIST_QUERY_KEYS } from "@/queries/playlist";

beforeEach(() => {
  vi.restoreAllMocks();
});

describe("playlist songs in the trash", () => {
  it("refreshes open playlists after files are trashed or restored", async () => {
    vi.spyOn(fileApi, "deleteFiles").mockResolvedValue(undefined);
    vi.spyOn(fileApi, "restoreFiles").mockResolvedValue(1);
    vi.spyOn(fileApi, "deleteFileVersion").mockResolvedValue(undefined as never);
    vi.spyOn(fileApi, "restoreVersion").mockResolvedValue(undefined as never);
    vi.spyOn(directoryApi, "deleteDirectory").mockResolvedValue(undefined);
    vi.spyOn(directoryApi, "restoreDirectories").mockResolvedValue(undefined as never);

    const app = createApp(defineComponent({ render: () => null }));
    app.use(createPinia());
    app.use(PiniaColada);
    const invalidate = vi
      .spyOn(
        app.runWithContext(() => useQueryCache()),
        "invalidateQueries",
      )
      .mockImplementation(() => undefined as never);
    const mutations = app.runWithContext(() => ({
      deleteDirectory: deleteDirectory(),
      deleteFiles: deleteFiles(),
      deleteVersion: deleteVersion(),
      restoreDirectories: restoreDirectories(),
      restoreFiles: restoreFiles(),
      restoreFileVersion: restoreFileVersion(),
      restoreFromAudit: restoreFromAudit(),
    }));

    const runs = [
      () => mutations.deleteFiles.mutateAsync({ ids: ["f1"] }),
      () => mutations.restoreFiles.mutateAsync(["f1"]),
      () => mutations.deleteVersion.mutateAsync({ fileId: "f1", versionId: "v1" }),
      () => mutations.restoreFileVersion.mutateAsync({ fileId: "f1", versionId: "v1" }),
      () =>
        mutations.deleteDirectory.mutateAsync({
          id: "d1",
          options: { force: true },
          originId: null,
        }),
      () => mutations.restoreDirectories.mutateAsync(["d1"]),
      () => mutations.restoreFromAudit.mutateAsync({ fileId: "f1", kind: "file" }),
    ];

    for (const run of runs) {
      invalidate.mockClear();
      // oxlint-disable-next-line no-await-in-loop
      await run();
      expect(invalidate).toHaveBeenCalledWith({ key: [...PLAYLIST_QUERY_KEYS.root, "detail"] });
    }

    app.unmount();
  });
});
