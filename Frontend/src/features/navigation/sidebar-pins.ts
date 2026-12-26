import type { SidebarItem, SidebarSection } from "@/features/navigation/sidebar";

/** Takes the pinned pages out of their sections, in the order they were pinned or dragged to. */
export const splitPinned = (sections: SidebarSection[], pins: string[]) => {
  const items = new Map(
    sections.flatMap((section) => section.items).map((item) => [item.to, item]),
  );
  // A page this account cannot open right now has no item, so its pin just does not show.
  const pinned = pins.flatMap((to): SidebarItem[] => {
    const item = items.get(to);

    return item ? [item] : [];
  });

  const rest = sections
    .map((section) => ({
      ...section,
      items: section.items.filter((item) => !pins.includes(item.to)),
    }))
    .filter((section) => section.items.length > 0);

  return { pinned, sections: rest };
};

/**
 * Applies a new order of the visible pins. Hidden ones keep their place between them, and a page
 * that was unpinned in the meantime stays unpinned.
 */
export const reorderPins = (pins: string[], visible: string[]) => {
  const next = visible.filter((pin) => pins.includes(pin));
  const shown = new Set(next);

  return pins.map((pin) => (shown.has(pin) ? next.shift()! : pin));
};

/** A change to the pins that can be applied again to a newer list. */
export type PinEdit = (pins: string[]) => string[];

export const applyPinEdits = (pins: string[], edits: PinEdit[]) =>
  edits.reduce((list, edit) => edit(list), pins);
