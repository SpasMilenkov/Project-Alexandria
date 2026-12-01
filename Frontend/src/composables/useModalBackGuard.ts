import { useMediaQuery } from "@vueuse/core";
import { onBeforeUnmount, onMounted, watch } from "vue";

/**
 * Lets the phone Back button close an open modal instead of leaving the page, by adding a
 * history entry while the modal is open. Modals that stay mounted while closed pass `isOpen`,
 * so a closed one never adds an entry.
 */
let lastGuardId = 0;

export const useModalBackGuard = (onBack: () => void, isOpen: () => boolean = () => true) => {
  const isMobile = useMediaQuery("(max-width: 767px)");

  let guardId: number | null = null;
  let guardHref = "";

  const handlePop = () => {
    // The synthetic entry was popped, so there is nothing left to clean up.
    window.removeEventListener("popstate", handlePop);
    guardId = null;
    onBack();
  };

  const addEntry = () => {
    if (guardId || !isMobile.value) return;

    lastGuardId += 1;
    guardId = lastGuardId;
    guardHref = location.href;
    history.pushState({ modalGuard: guardId }, "");
    window.addEventListener("popstate", handlePop);
  };

  const removeEntry = () => {
    if (!guardId) return;

    window.removeEventListener("popstate", handlePop);

    // A router replace copies the marker onto the next page's entry, so the entry only counts
    // as ours while the URL is unchanged too. Going back from anywhere else leaves the page.
    const isOwnEntry = history.state?.modalGuard === guardId && location.href === guardHref;
    guardId = null;

    if (isOwnEntry) history.back();
  };

  onMounted(() => {
    if (isOpen()) addEntry();
  });

  watch(isOpen, (open) => {
    if (open) {
      addEntry();
      return;
    }

    removeEntry();
  });

  onBeforeUnmount(removeEntry);
};
