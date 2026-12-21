import { useEventListener, usePreferredReducedMotion } from "@vueuse/core";
import { type CSSProperties, type Ref, computed, nextTick, ref } from "vue";

import { cornerEdges, nearestCorner } from "@/features/player/snap-corner";
import { usePlayerStore } from "@/stores/stream-player";

const DRAG_THRESHOLD_PX = 4;
const SNAP_DURATION_MS = 260;
const SNAP_EASING = "cubic-bezier(0.2, 0.8, 0.2, 1)";
const MARGIN = "clamp(0.75rem, 2vw, 1.5rem)";
const CONTROLS = "button, input";

interface FloatingPlayerOptions {
  card: Ref<HTMLElement | null>;
  isFloating: () => boolean;
}

interface DragStart {
  x: number;
  y: number;
  rect: DOMRect;
}

const clamp = (value: number, min: number, max: number) => Math.max(min, Math.min(max, value));

/**
 * Keeps a player card in a corner of the screen and lets it be dragged to another one from
 * anywhere but its buttons and sliders. CSS holds the corner, so the card stays in place when
 * the window or the card itself changes size.
 */
export const useFloatingPlayer = ({ card, isFloating }: FloatingPlayerOptions) => {
  const store = usePlayerStore();
  const motion = usePreferredReducedMotion();

  const isDragging = ref(false);
  const offset = ref({ x: 0, y: 0 });

  let start: DragStart | null = null;
  let snap: Animation | null = null;
  let swallowClick = false;

  const floatingStyle = computed<CSSProperties>(() => {
    if (!isFloating()) return {};

    const { vertical, horizontal } = cornerEdges(store.snapCorner);
    const style: CSSProperties = {
      position: "fixed",
      [vertical]: MARGIN,
      [horizontal]: MARGIN,
    };

    if (isDragging.value) {
      style.transform = `translate(${offset.value.x}px, ${offset.value.y}px)`;
    }

    return style;
  });

  const glideFrom = async (from: DOMRect) => {
    await nextTick();

    const element = card.value;
    if (!element || motion.value === "reduce") return;

    const to = element.getBoundingClientRect();
    snap = element.animate(
      [
        { transform: `translate(${from.left - to.left}px, ${from.top - to.top}px)` },
        { transform: "none" },
      ],
      { duration: SNAP_DURATION_MS, easing: SNAP_EASING },
    );
  };

  const beginDrag = (element: HTMLElement, pointerId: number) => {
    element.setPointerCapture(pointerId);
    store.closeTransientSurfaces();
    isDragging.value = true;
    swallowClick = true;
  };

  useEventListener(card, "pointerdown", (event: PointerEvent) => {
    swallowClick = false;

    const element = card.value;
    if (!element || !isFloating() || event.button !== 0) return;
    if ((event.target as Element).closest(CONTROLS)) return;

    snap?.finish();
    start = { x: event.clientX, y: event.clientY, rect: element.getBoundingClientRect() };
  });

  // On the window, because a quick flick leaves the card before the drag has begun.
  useEventListener(window, "pointermove", (event: PointerEvent) => {
    const element = card.value;
    if (!start || !element) return;

    const x = event.clientX - start.x;
    const y = event.clientY - start.y;

    if (!isDragging.value) {
      if (Math.hypot(x, y) < DRAG_THRESHOLD_PX) return;
      beginDrag(element, event.pointerId);
    }

    const { rect } = start;
    offset.value = {
      x: clamp(x, -rect.left, window.innerWidth - rect.right),
      y: clamp(y, -rect.top, window.innerHeight - rect.bottom),
    };
  });

  const endDrag = () => {
    start = null;

    const element = card.value;
    if (!isDragging.value || !element) return;

    const from = element.getBoundingClientRect();
    const corner = nearestCorner(from, window.innerWidth, window.innerHeight);

    store.setSnapCorner(corner);
    isDragging.value = false;
    offset.value = { x: 0, y: 0 };
    void glideFrom(from);
  };

  useEventListener(window, ["pointerup", "pointercancel"], endDrag);

  // Letting go over a link or the picture must not also follow or press it.
  useEventListener(
    card,
    "click",
    (event: MouseEvent) => {
      if (!swallowClick) return;

      swallowClick = false;
      event.preventDefault();
      event.stopPropagation();
    },
    { capture: true },
  );

  // The browser's own link and image dragging would cancel the pointer.
  useEventListener(card, "dragstart", (event: DragEvent) => {
    if (isFloating()) event.preventDefault();
  });

  return { floatingStyle, isDragging };
};
