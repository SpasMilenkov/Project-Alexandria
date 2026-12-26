import { useQuery } from "@pinia/colada";
import { useLocalStorage } from "@vueuse/core";
import { type MaybeRefOrGetter, computed, nextTick, shallowRef, toValue, watch } from "vue";

import type { SidebarSection } from "@/features/navigation/sidebar";

import { useAppToast } from "@/composables/useAppToast";
import {
  type PinEdit,
  applyPinEdits,
  reorderPins,
  splitPinned,
} from "@/features/navigation/sidebar-pins";
import { updatePinnedPages } from "@/mutations/settings";
import { sidebarSettings } from "@/queries/settings";
import { useAuthStore } from "@/stores/auth";

// A row that changes sections is built again, which would drop a keyboard user back at the top of
// the page.
const keepKeyboardFocus = () => {
  const focused = document.activeElement;
  if (!focused?.matches(":focus-visible")) return;

  const page = focused.closest<HTMLElement>("[data-sidebar-page]")?.dataset.sidebarPage;
  if (page === undefined) return;

  const control = `[data-sidebar-page="${page}"] ${focused.localName}`;

  void nextTick(() => {
    // A closed section keeps a copy of the current page that cannot take the focus.
    [...document.querySelectorAll<HTMLElement>(control)]
      .find((element) => !element.closest("[inert]"))
      ?.focus();
  });
};

/** The pages someone pinned to the top of the sidebar, and the sections without them. */
export const useSidebarPins = (sections: MaybeRefOrGetter<SidebarSection[]>) => {
  const auth = useAuthStore();
  const appToast = useAppToast();
  const { data: settings } = useQuery(sidebarSettings());
  const { mutateAsync: savePins } = updatePinnedPages();

  const userId = computed(() => auth.user?.user.id ?? "");

  // Only lets the sidebar open with the pins in place, until the server's list arrives. Other tabs
  // write it too, so following their changes could bring back an older list.
  const lastSeen = useLocalStorage<string[]>(() => `alexandria:pinned-pages:${userId.value}`, [], {
    listenToStorageChanges: false,
    writeDefaults: false,
  });
  const unsaved = shallowRef<PinEdit[]>([]);

  const pins = computed(() =>
    applyPinEdits(settings.value?.pinnedPages ?? lastSeen.value, unsaved.value),
  );

  watch(
    settings,
    (loaded) => {
      if (loaded) lastSeen.value = loaded.pinnedPages;
    },
    { immediate: true },
  );
  watch(pins, keepKeyboardFocus);

  const change = async (edit: PinEdit) => {
    const owner = userId.value;
    unsaved.value = [...unsaved.value, edit];

    try {
      await savePins(edit);
    } catch (error) {
      if (userId.value === owner) appToast.error("Couldn't save your pinned pages", error);
    } finally {
      unsaved.value = unsaved.value.filter((other) => other !== edit);
    }
  };

  const pin = (to: string) => change((list) => (list.includes(to) ? list : [...list, to]));

  const unpin = (to: string) => change((list) => list.filter((item) => item !== to));

  const reorder = (visible: string[]) => change((list) => reorderPins(list, visible));

  const split = computed(() => splitPinned(toValue(sections), pins.value));

  return {
    pin,
    pinned: computed(() => split.value.pinned),
    reorder,
    sections: computed(() => split.value.sections),
    unpin,
  };
};
