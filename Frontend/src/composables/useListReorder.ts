import { useEventListener } from "@vueuse/core";
import { nextTick, onUnmounted, ref, shallowRef } from "vue";

const DRAG_THRESHOLD_PX = 6;
const OUTSIDE_REACH_PX = 32;

interface Point {
  x: number;
  y: number;
}

interface ListReorderOptions<Key extends string | number> {
  /** The items in their current order. */
  keys: () => Key[];
  reorder: (keys: Key[]) => void;
  label: (key: Key) => string;
}

interface PointerSession<Key> {
  pointerId: number;
  key: Key;
  handle: HTMLElement;
  scroll: HTMLElement | null;
  start: Point;
}

const rowUnder = (list: HTMLElement, { x, y }: Point) => {
  const row = document.elementFromPoint(x, y)?.closest<HTMLElement>("[data-reorder-item]");

  return row && list.contains(row) ? row : null;
};

// Dropping just past either end of a short list still means its first or last place.
const rowAtNearEnd = (list: HTMLElement, { x, y }: Point) => {
  const { left, right, top, bottom } = list.getBoundingClientRect();

  if (x < left - OUTSIDE_REACH_PX || x > right + OUTSIDE_REACH_PX) return null;

  const rows = list.querySelectorAll<HTMLElement>("[data-reorder-item]");

  if (y < top && y >= top - OUTSIDE_REACH_PX) return rows[0] ?? null;
  if (y >= bottom && y <= bottom + OUTSIDE_REACH_PX) return rows[rows.length - 1] ?? null;

  return null;
};

const scrollParent = (list: HTMLElement | null) => {
  let parent = list?.parentElement ?? null;

  while (parent) {
    if (/(?:auto|scroll)/u.test(getComputedStyle(parent).overflowY)) return parent;

    parent = parent.parentElement;
  }

  return null;
};

/**
 * Reorders a vertical list by dragging or with the keyboard. Every row needs
 * `data-reorder-item="key"`, and the element that should keep the focus after a move needs
 * `data-reorder-handle="key"`.
 */
export const useListReorder = <Key extends string | number>(options: ListReorderOptions<Key>) => {
  const list = ref<HTMLElement | null>(null);
  const dragging = shallowRef<Key | null>(null);
  const dropTarget = shallowRef<{ key: Key; after: boolean } | null>(null);
  const announcement = ref("");
  let session: PointerSession<Key> | null = null;
  let point = { x: 0, y: 0 };
  let frame = 0;
  let swallowClick = false;

  const cancel = () => {
    cancelAnimationFrame(frame);
    const current = session;
    session = null;

    if (current?.handle.hasPointerCapture(current.pointerId))
      current.handle.releasePointerCapture(current.pointerId);

    dragging.value = null;
    dropTarget.value = null;
    frame = 0;
  };

  const focusHandle = (key: Key) => {
    void nextTick(() => {
      list.value?.querySelector<HTMLElement>(`[data-reorder-handle="${key}"]`)?.focus();
    });
  };

  const moveTo = (key: Key, target: number) => {
    const next = [...options.keys()];
    const index = next.indexOf(key);

    if (index < 0 || target < 0 || target >= next.length || index === target) return;

    next.splice(index, 1);
    next.splice(target, 0, key);
    options.reorder(next);
    announcement.value = `${options.label(key)} moved to position ${target + 1} of ${next.length}.`;
    focusHandle(key);
  };

  const updateTarget = () => {
    if (!list.value) return;

    const row = rowUnder(list.value, point) ?? rowAtNearEnd(list.value, point);
    const key = options.keys().find((candidate) => String(candidate) === row?.dataset.reorderItem);

    if (!row || key === undefined) {
      dropTarget.value = null;

      return;
    }

    const bounds = row.getBoundingClientRect();
    const after = point.y >= bounds.top + bounds.height / 2;

    if (dropTarget.value?.key !== key || dropTarget.value.after !== after)
      dropTarget.value = { key, after };
  };

  const scrollFrame = () => {
    if (!session || dragging.value === null) return;

    const scroll = session.scroll;

    if (scroll) {
      const bounds = scroll.getBoundingClientRect();
      const top = Math.max(0, bounds.top);
      const bottom = Math.min(window.innerHeight, bounds.bottom);

      if (point.y < top + 40) scroll.scrollTop -= 8;
      else if (point.y > bottom - 40) scroll.scrollTop += 8;
    }

    updateTarget();
    frame = requestAnimationFrame(scrollFrame);
  };

  const start = (key: Key, event: PointerEvent) => {
    if (event.button !== 0 || !event.isPrimary || options.keys().length < 2) return;
    if (!(event.currentTarget instanceof HTMLElement)) return;

    cancel();
    event.currentTarget.focus({ preventScroll: true });
    point = { x: event.clientX, y: event.clientY };
    session = {
      pointerId: event.pointerId,
      key,
      handle: event.currentTarget,
      scroll: scrollParent(list.value),
      start: point,
    };
  };

  const keyboard = (key: Key, event: KeyboardEvent) => {
    const keys = options.keys();
    const index = keys.indexOf(key);
    let target = index;

    if (event.key === "ArrowUp") target--;
    else if (event.key === "ArrowDown") target++;
    else if (event.key === "Home") target = 0;
    else if (event.key === "End") target = keys.length - 1;
    else return;

    event.preventDefault();
    event.stopPropagation();
    moveTo(key, target);
  };

  useEventListener(window, "pointermove", (event) => {
    if (!session || event.pointerId !== session.pointerId) return;

    point = { x: event.clientX, y: event.clientY };

    if (dragging.value === null) {
      if (Math.hypot(point.x - session.start.x, point.y - session.start.y) < DRAG_THRESHOLD_PX)
        return;

      // Capturing any earlier would take the click away from a link inside the row.
      session.handle.setPointerCapture(session.pointerId);
      dragging.value = session.key;
      swallowClick = true;
      announcement.value = `Moving ${options.label(session.key)}. Release to place, or press Escape to cancel.`;
      scrollFrame();
    }

    updateTarget();
  });

  useEventListener(window, "pointerup", (event) => {
    // The click that ends a drag follows right away, so later ones have to go through again.
    setTimeout(() => {
      swallowClick = false;
    });

    if (!session || event.pointerId !== session.pointerId) return;

    point = { x: event.clientX, y: event.clientY };
    const key = dragging.value;

    if (key !== null) updateTarget();

    const target = dropTarget.value;
    const keys = options.keys();
    cancel();

    if (key === null || !target || key === target.key) return;

    const index = keys.indexOf(key);
    let position = keys.indexOf(target.key);

    if (position < 0 || index < 0) return;
    if (target.after) position++;
    if (index < position) position--;

    moveTo(key, position);
  });

  useEventListener(window, "pointercancel", (event) => {
    if (event.pointerId !== session?.pointerId) return;

    if (dragging.value !== null) announcement.value = "Move cancelled.";
    swallowClick = false;
    cancel();
  });

  useEventListener(
    list,
    "click",
    (event: MouseEvent) => {
      if (!swallowClick) return;

      swallowClick = false;
      event.preventDefault();
      event.stopPropagation();
    },
    { capture: true },
  );

  useEventListener(list, "lostpointercapture", (event) => {
    // A finger is captured by whatever it touched, such as the icon in the handle, and that one
    // reports its loss when the handle takes over.
    if (event.pointerId === session?.pointerId && event.target === session.handle) cancel();
  });

  useEventListener(window, "blur", cancel);

  useEventListener(
    window,
    "keydown",
    (event) => {
      if (event.key !== "Escape" || dragging.value === null) return;

      event.preventDefault();
      event.stopPropagation();
      announcement.value = "Move cancelled.";
      cancel();
    },
    { capture: true },
  );

  onUnmounted(cancel);

  return { list, dragging, dropTarget, announcement, start, keyboard };
};
