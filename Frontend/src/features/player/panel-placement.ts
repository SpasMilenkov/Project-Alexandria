const PANEL_GAP = 16;

/**
 * Places the queue or settings panel next to the player its button belongs to, clear of the
 * player itself. A mini player in a top corner leaves no room above it, so the panel goes below.
 */
export const placePlayerPanel = (trigger: HTMLElement, width: number): Record<string, string> => {
  const button = trigger.getBoundingClientRect();
  const player = (trigger.closest(".player-card") ?? trigger).getBoundingClientRect();

  const left = Math.min(
    Math.max(button.right - width, PANEL_GAP),
    window.innerWidth - width - PANEL_GAP,
  );

  const style: Record<string, string> = {
    position: "fixed",
    left: `${left}px`,
    width: `${width}px`,
    zIndex: "40",
  };

  const isInTopHalf = player.top + player.height / 2 < window.innerHeight / 2;
  if (isInTopHalf) style.top = `${player.bottom + PANEL_GAP}px`;
  else style.bottom = `${window.innerHeight - player.top + PANEL_GAP}px`;

  return style;
};
