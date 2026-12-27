import { type Ref, computed, watch } from "vue";

/**
 * Scrolls to `target` once the rows of another page or filter are on screen. A pinned header can
 * change either one from halfway down the list. Refreshing the same rows never scrolls.
 */
export const useScrollToNewRows = <Query extends object>(
  target: Readonly<Ref<HTMLElement | null>>,
  query: Readonly<Ref<Query>>,
  showsPreviousRows: Readonly<Ref<boolean>>,
) => {
  // The previous rows stay on screen while the next ones load, so this trails `query` until then.
  const shownQuery = computed<Query>((previous) => {
    if (previous && showsPreviousRows.value) return previous;

    return query.value;
  });

  watch(shownQuery, () => target.value?.scrollIntoView({ block: "start" }), { flush: "post" });
};
