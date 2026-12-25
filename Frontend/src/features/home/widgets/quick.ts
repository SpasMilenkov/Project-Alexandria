import { HomeQuickAccessStyle, HomeQuickUploadStyle } from "@/enums/home-widget";

export const HOME_QUICK_ACCESS_STYLES = [
  {
    value: HomeQuickAccessStyle.Tiles,
    label: "Tiles",
    description: "Simple cards in a grid.",
  },
  {
    value: HomeQuickAccessStyle.List,
    label: "List",
    description: "Familiar rows for your favorites.",
  },
  {
    value: HomeQuickAccessStyle.Chips,
    label: "Chips",
    description: "Compact bookmarks that wrap.",
  },
];

export const HOME_QUICK_UPLOAD_STYLES = [
  {
    value: HomeQuickUploadStyle.DropZone,
    label: "Drop zone",
    description: "A quiet target for files and folders.",
  },
  {
    value: HomeQuickUploadStyle.Actions,
    label: "Actions",
    description: "Files, folders and archives within reach.",
  },
  {
    value: HomeQuickUploadStyle.Pulse,
    label: "Pulse",
    description: "A round target that responds to dragging.",
  },
];

interface HomeAccessLimits {
  minWidth: number;
  maxWidth: number;
  minHeight: number;
  maxHeight: number;
  gap: number;
  /** How much smaller items may get to sit side by side instead of stacked. */
  tolerance: number;
}

export const HOME_ACCESS_TILES: HomeAccessLimits = {
  minWidth: 68,
  maxWidth: 176,
  minHeight: 54,
  maxHeight: 128,
  gap: 8,
  tolerance: 0.95,
};

export const HOME_ACCESS_ROWS: HomeAccessLimits = {
  minWidth: 200,
  maxWidth: Number.POSITIVE_INFINITY,
  minHeight: 32,
  maxHeight: 48,
  gap: 0,
  tolerance: 1.01,
};

// How much wider than tall a tile is when neither side has room to spare.
const TILE_RATIO = 1.35;

/** Shows as many items as fit, then makes them as large as it can. Rows always fit whole. */
export const homeAccessGrid = (
  area: { width: number; height: number },
  count: number,
  { minWidth, maxWidth, minHeight, maxHeight, gap, tolerance }: HomeAccessLimits,
) => {
  const fitting = (space: number, least: number) =>
    Math.max(1, Math.floor((space + gap) / (least + gap)));
  const most = Math.min(Math.max(1, count), fitting(area.width, minWidth));
  const mostRows = fitting(area.height, minHeight);

  const options = Array.from({ length: most }, (_, index) => {
    const columns = index + 1;
    const rows = Math.max(1, Math.min(mostRows, Math.ceil(count / columns)));
    const width = Math.min(maxWidth, (area.width + gap) / columns - gap);
    const height = Math.min(maxHeight, (area.height + gap) / rows - gap);

    return {
      columns,
      rows,
      width,
      height,
      shown: Math.min(count, columns * rows),
      size: Math.min(width / TILE_RATIO, height),
    };
  });

  return options.reduce((best, option) => {
    if (option.shown !== best.shown) return option.shown > best.shown ? option : best;

    // More columns only pay off when they save a row. Otherwise the last row is left emptier.
    const needed = option.rows < best.rows ? best.size * tolerance : best.size * 1.01;

    return option.size >= needed ? option : best;
  });
};

const CHIP_GAP = 6;
// Icon, gap and side padding, then a slightly generous width per letter at the larger size.
const CHIP_FRAME = 46;
const CHIP_LETTER = 8;

/** Chips use the larger size while every row of them still fits, then step down. */
export const homeAccessChipHeight = (area: { width: number; height: number }, names: string[]) => {
  let rows = 1;
  let used = 0;

  for (const name of names) {
    const width = Math.min(area.width, CHIP_FRAME + name.length * CHIP_LETTER);

    if (used > 0 && used + CHIP_GAP + width > area.width) {
      rows += 1;
      used = width;
    } else used += (used > 0 ? CHIP_GAP : 0) + width;
  }

  const large = rows * (32 + CHIP_GAP) - CHIP_GAP <= area.height;
  const least = large ? 32 : 26;
  const fitting = Math.max(1, Math.floor((area.height + CHIP_GAP) / (least + CHIP_GAP)));

  return Math.max(least, Math.min(38, (area.height + CHIP_GAP) / fitting - CHIP_GAP));
};
