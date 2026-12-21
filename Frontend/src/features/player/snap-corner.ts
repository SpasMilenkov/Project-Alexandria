export type SnapCorner = "tl" | "tr" | "bl" | "br";

interface CornerEdges {
  vertical: "top" | "bottom";
  horizontal: "left" | "right";
}

const EDGES: Record<SnapCorner, CornerEdges> = {
  tl: { vertical: "top", horizontal: "left" },
  tr: { vertical: "top", horizontal: "right" },
  bl: { vertical: "bottom", horizontal: "left" },
  br: { vertical: "bottom", horizontal: "right" },
};

export const cornerEdges = (corner: SnapCorner) => EDGES[corner];

export const nearestCorner = (
  rect: Pick<DOMRect, "left" | "top" | "width" | "height">,
  viewportWidth: number,
  viewportHeight: number,
): SnapCorner => {
  const isRight = rect.left + rect.width / 2 > viewportWidth / 2;
  const isBottom = rect.top + rect.height / 2 > viewportHeight / 2;

  if (isRight && isBottom) return "br";
  if (isRight) return "tr";
  if (isBottom) return "bl";
  return "tl";
};
