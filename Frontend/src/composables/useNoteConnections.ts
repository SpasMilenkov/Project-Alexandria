import { useQueryCache } from "@pinia/colada";
import { computed, watch } from "vue";

import { type ResolvingLink, splitNoteConnections } from "@/features/notes/link-targets";
import { type NoteLinkRef, extractNoteLinks } from "@/features/notes/links";
import { getLinkTarget } from "@/queries/links";
import { logger } from "@/utils/logger";

/**
 * The links in a note's draft, split into the files it uses and everything else. Each link's
 * target is the same cached lookup its row shows, so sorting them costs no extra request.
 */
export const useNoteConnections = (markdown: () => string) => {
  const queryCache = useQueryCache();

  const links = computed(() => extractNoteLinks(markdown()));

  const entries = computed(() =>
    links.value.map((link) => ({
      entry: queryCache.ensure(getLinkTarget({ id: link.id, kind: link.kind })),
      link,
    })),
  );

  // Rows look their targets up as they mount, but a link waiting to be sorted has no row yet.
  // Only links never looked up are asked for, since the draft changes on every pause in typing.
  watch(
    entries,
    (current) => {
      const unasked = current.filter(
        ({ entry }) => entry.state.value.status === "pending" && entry.asyncStatus.value === "idle",
      );

      for (const { entry } of unasked) {
        queryCache.refresh(entry).catch((error: unknown) => {
          // The entry keeps the error, and the link then shows as unavailable.
          logger.debug("A link target could not be looked up", error);
        });
      }
    },
    { immediate: true },
  );

  const split = computed(() =>
    splitNoteConnections<NoteLinkRef>(
      entries.value.map(({ entry, link }): ResolvingLink<NoteLinkRef> => {
        const { data, status } = entry.state.value;

        return { isSettled: status !== "pending", link, target: data };
      }),
    ),
  );

  return {
    files: computed(() => split.value.files),
    isSettling: computed(() => split.value.isSettling),
    links: computed(() => split.value.links),
  };
};
