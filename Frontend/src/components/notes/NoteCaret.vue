<script setup lang="ts">
import type { Editor } from "@tiptap/vue-3";

import { useEventListener, useResizeObserver, useTimeoutFn } from "@vueuse/core";
import { computed, onBeforeUnmount, onMounted, ref, useTemplateRef } from "vue";

import {
  CARET_REST_MS,
  type CaretBox,
  type CaretMove,
  SWOOP_MS,
  caretBoxFrom,
  caretMove,
  glideDuration,
  sameCaretBox,
} from "@/features/notes/smooth-caret";
import { logger } from "@/utils/logger";

// A caret drawn over the rich editor that glides to each new position, like Word's smooth
// typing. It is only drawn for a plain cursor in a focused editor; selections, IME composition
// and an unfocused window keep the browser's own behaviour.
const { editor } = defineProps<{ editor: Editor }>();

// True while this caret is drawn, so the editor hides the browser's caret only then.
const active = defineModel<boolean>("active", { required: true });

const caret = useTemplateRef<HTMLElement>("caret");
const box = ref<CaretBox | null>(null);
const move = ref<CaretMove>("jump");
const moveMs = ref(0);
const resting = ref(false);
let lastGlideAt: number | null = null;

const { start: restAfterPause, stop: stopRestTimer } = useTimeoutFn(
  () => {
    resting.value = true;
  },
  CARET_REST_MS,
  { immediate: false },
);

const hide = () => {
  active.value = false;
  box.value = null;
  resting.value = false;
  stopRestTimer();
};

const measure = (): CaretBox | null => {
  const origin = caret.value?.parentElement;

  if (!origin || editor.isDestroyed) return null;

  const { view, state } = editor;

  if (!view.hasFocus() || !state.selection.empty || view.composing) return null;

  try {
    return caretBoxFrom(view.coordsAtPos(state.selection.head), origin.getBoundingClientRect());
  } catch (error) {
    logger.warn("Couldn't place the note caret, showing the browser's instead", error);
    return null;
  }
};

// The typed letter fades in over the same time the caret takes to reach it, so the two arrive
// together, a letter that wraps the line included. The letter sits inside the editor, outside
// this component, so the duration goes on the shared box both are drawn in; the template never
// binds that box's style.
const startMove = (kind: CaretMove) => {
  const now = performance.now();

  if (kind === "swoop") {
    moveMs.value = SWOOP_MS;
  } else {
    moveMs.value = glideDuration(lastGlideAt === null ? null : now - lastGlideAt);
  }

  lastGlideAt = now;
  caret.value?.parentElement?.style.setProperty("--note-glide-ms", `${moveMs.value}ms`);
};

const place = (glide: boolean) => {
  const next = measure();

  if (!next) {
    hide();
    return;
  }

  // Transactions that leave the caret where it was (a mark toggled, a save's meta update)
  // keep the same box, so nothing re-renders.
  if (!sameCaretBox(box.value, next)) {
    move.value = glide ? caretMove(box.value, next) : "jump";
    box.value = next;

    if (move.value !== "jump") startMove(move.value);
  }

  active.value = true;
  resting.value = false;
  restAfterPause();
};

// Measuring waits for the frame, so a burst of transactions costs one layout read and the caret
// lands in the same paint as the text. A layout change in the batch makes the whole batch snap.
let frame = 0;
let glideInFrame = true;

const schedule = (glide: boolean) => {
  glideInFrame = frame === 0 ? glide : glideInFrame && glide;

  if (frame !== 0) return;

  frame = requestAnimationFrame(() => {
    frame = 0;
    place(glideInFrame);
  });
};

const followEdit = () => schedule(true);
const snap = () => schedule(false);

onMounted(() => {
  editor.on("transaction", followEdit);
  editor.on("focus", snap);
  editor.on("blur", hide);
  snap();
});

onBeforeUnmount(() => {
  editor.off("transaction", followEdit);
  editor.off("focus", snap);
  editor.off("blur", hide);

  if (frame !== 0) cancelAnimationFrame(frame);

  active.value = false;
});

// Reflowed text moves the caret without a transaction: panels opening, the window resizing,
// an embed's preview loading.
useResizeObserver(() => editor.view.dom, snap);

// The browser hides its caret while another window has focus; the editor keeps its focus then.
useEventListener(window, "blur", hide);
useEventListener(window, "focus", snap);

const caretStyle = computed(() => {
  if (!box.value) return {};

  const placement = {
    height: `${box.value.height}px`,
    transform: `translate3d(${box.value.left - 1}px, ${box.value.top}px, 0)`,
  };

  // Outside a glide or swoop the transition property falls back to `all`, so a duration left in
  // place would turn every jump and height change into a transition.
  if (move.value === "jump") return placement;

  return { ...placement, transitionDuration: `${moveMs.value}ms` };
});
</script>

<template>
  <span
    ref="caret"
    aria-hidden="true"
    class="note-caret pointer-events-none absolute top-0 left-0 w-0.5 rounded-full bg-gray-900 dark:bg-gray-100"
    :class="{
      'note-caret-glides': move === 'glide',
      'note-caret-swoops': move === 'swoop',
      'note-caret-resting': resting,
      invisible: !box,
    }"
    :style="caretStyle"
  />
</template>

<style scoped>
.note-caret {
  will-change: transform;
}

/* Only transform moves: the compositor runs it on its own, while a height transition would
   restyle and lay out the page on every frame. Both moves start one frame in, because their
   first frame would otherwise show the caret still behind the letter that just appeared. The
   duration comes from the script. */
.note-caret-glides,
.note-caret-swoops {
  transition-property: transform;
  transition-delay: -16ms;
}

/* An even pace, so consecutive glides along a line join up. */
.note-caret-glides {
  transition-timing-function: linear;
}

/* Most of the way in the first frames, then settling onto the new line. */
.note-caret-swoops {
  transition-timing-function: cubic-bezier(0.2, 0, 0, 1);
}

.note-caret-resting {
  animation: note-caret-blink 1.06s steps(1) infinite;
}

@keyframes note-caret-blink {
  0% {
    opacity: 1;
  }

  50% {
    opacity: 0;
  }
}
</style>

<style>
/* The letter just typed, marked by the NoteTypedText extension. It fades in at the caret's pace,
   only while this caret is drawn: the browser's own caret moves instantly, and so should the
   text. */
.note-caret-host .note-typed {
  animation: var(--note-glide-ms, 75ms) linear both;
}

/* Two names for one fade: the extension alternates them so the fade restarts on a reused span. */
.note-caret-host .note-typed-0 {
  animation-name: note-typed-in-0;
}

.note-caret-host .note-typed-1 {
  animation-name: note-typed-in-1;
}

@keyframes note-typed-in-0 {
  from {
    opacity: 0;
  }
}

@keyframes note-typed-in-1 {
  from {
    opacity: 0;
  }
}
</style>
