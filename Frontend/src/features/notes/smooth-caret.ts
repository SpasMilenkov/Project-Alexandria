import { clamp } from "@/utils/math";

// Where the caret sits, relative to the box it is drawn in.
export interface CaretBox {
  left: number;
  top: number;
  height: number;
}

interface ViewportRect {
  left: number;
  top: number;
  bottom: number;
}

// The caret stays solid while keys keep coming and blinks once typing pauses, as the system
// caret does, so it never disappears mid-word.
export const CARET_REST_MS = 500;

// A glide lasts about as long as the gap to the previous one, so steady typing reads as one
// continuous movement rather than a dart and a stop per letter. Bursts and pauses stay inside
// these bounds; a lone keystroke gets the default.
const GLIDE_MIN_MS = 45;
const GLIDE_MAX_MS = 90;
const GLIDE_DEFAULT_MS = 75;

export const caretBoxFrom = (
  coords: ViewportRect,
  origin: Pick<ViewportRect, "left" | "top">,
): CaretBox => ({
  height: coords.bottom - coords.top,
  left: coords.left - origin.left,
  top: coords.top - origin.top,
});

export const sameCaretBox = (a: CaretBox | null, b: CaretBox): boolean =>
  a !== null && a.left === b.left && a.top === b.top && a.height === b.height;

// How the caret gets to its next position:
// - glide: along the line, at the typing rhythm, so consecutive glides join up;
// - swoop: to the line just above or below (Enter, a wrap), fast at first and settling at the
//   end, so the sweep back across the line reads as one quick swoop rather than a streak;
// - jump: anything farther, a click or Ctrl+End, where any travel would read as lag.
export type CaretMove = "glide" | "swoop" | "jump";

export const SWOOP_MS = 60;

// Paragraph spacing puts the next paragraph's line further away than a wrapped line.
const SWOOP_LINES = 2.5;

export const caretMove = (from: CaretBox | null, to: CaretBox): CaretMove => {
  if (!from) return "jump";

  const distance = Math.abs(to.top - from.top);

  if (distance < Math.min(from.height, to.height) / 2) return "glide";
  if (distance <= Math.max(from.height, to.height) * SWOOP_LINES) return "swoop";

  return "jump";
};

export const glideDuration = (sinceLastGlideMs: number | null): number => {
  if (sinceLastGlideMs === null || sinceLastGlideMs > GLIDE_MAX_MS * 2) return GLIDE_DEFAULT_MS;

  return clamp(Math.round(sinceLastGlideMs), GLIDE_MIN_MS, GLIDE_MAX_MS);
};
