<script setup lang="ts">
import { useElementSize } from "@vueuse/core";
import { computed, ref } from "vue";

import type { DirectorySummaryDto } from "@/api/directory";
import type { FileResult } from "@/api/file";

import { HomeQuickAccessStyle } from "@/enums/home-widget";
import { homeFileVisual } from "@/features/home/widgets/files";
import {
  HOME_ACCESS_ROWS,
  HOME_ACCESS_TILES,
  homeAccessChipHeight,
  homeAccessGrid,
} from "@/features/home/widgets/quick";
import { resolveFontStack, useSettingsStore } from "@/stores/settings";
import { splitNameLines, truncateMiddle } from "@/utils/files/file-name";
import { clamp } from "@/utils/math";

const {
  folders,
  files,
  accessStyle,
  disabled = false,
} = defineProps<{
  folders: DirectorySummaryDto[];
  files: FileResult[];
  accessStyle: HomeQuickAccessStyle;
  disabled?: boolean;
}>();

const emit = defineEmits<{
  openFolder: [id: string, name: string];
  openFile: [file: FileResult];
}>();

const settings = useSettingsStore();

const items = computed(() => [
  ...folders.map((folder) => ({
    id: folder.id,
    name: folder.name,
    isFile: false,
    icon: "i-lucide-folder",
    color: undefined,
    open: () => emit("openFolder", folder.id, folder.name),
  })),
  ...files.map((file) => ({
    id: file.fileId,
    name: file.fileName,
    isFile: true,
    ...homeFileVisual(file),
    open: () => emit("openFile", file),
  })),
]);

const body = ref<HTMLElement | null>(null);
// The border box leaves the scrollbar out, so showing one cannot change the number of columns.
const { width, height } = useElementSize(body, undefined, { box: "border-box" });

const area = computed(() => ({ width: width.value, height: height.value }));

const grid = computed(() =>
  homeAccessGrid(
    area.value,
    items.value.length,
    accessStyle === HomeQuickAccessStyle.List ? HOME_ACCESS_ROWS : HOME_ACCESS_TILES,
  ),
);

const chipHeight = computed(() =>
  homeAccessChipHeight(
    area.value,
    items.value.map((item) => item.name),
  ),
);

// Unlike the border box, this follows the scrollbar, which narrows the names but not the grid.
const { width: contentWidth } = useElementSize(body);

// What an item needs besides its name: icon, gap and side padding.
const ITEM_FRAME = 46;
const LIST_COLUMN_GAP = 16;
const TILE_FRAME = 8;
// A whole name may come closer to the edge of a tile than a shortened one, which always fills it.
const TILE_SLACK = 6;

const nameSpace = computed(() => {
  if (accessStyle === HomeQuickAccessStyle.Chips)
    return {
      width: contentWidth.value - ITEM_FRAME,
      fontSize: clamp(chipHeight.value * 0.42, 12, 14),
    };

  const { columns } = grid.value;

  if (accessStyle === HomeQuickAccessStyle.List) {
    const column = (contentWidth.value + LIST_COLUMN_GAP) / columns - LIST_COLUMN_GAP;

    return { width: column - ITEM_FRAME, fontSize: 14 };
  }

  const { gap, maxWidth } = HOME_ACCESS_TILES;
  const tile = Math.min(maxWidth, (contentWidth.value + gap) / columns - gap);

  return { width: tile - TILE_FRAME, fontSize: clamp(tile * 0.11, 12, 14) };
});

const fit = computed(() => {
  const nameSize = { "--name-size": `${nameSpace.value.fontSize}px` };

  if (accessStyle === HomeQuickAccessStyle.Chips)
    return { ...nameSize, "--item-height": `${chipHeight.value}px` };

  return {
    ...nameSize,
    "--columns": grid.value.columns,
    "--item-width": `${grid.value.width}px`,
    "--item-height": `${grid.value.height}px`,
  };
});

const canvas = document.createElement("canvas").getContext("2d");

const textWidth = (text: string, font: string) => {
  if (!canvas) return 0;

  canvas.font = font;

  return canvas.measureText(text).width;
};

const names = computed(() => {
  const { width: space, fontSize } = nameSpace.value;
  const font = `500 ${fontSize}px ${resolveFontStack(settings.fontFamily)}`;
  const fits = (text: string) => textWidth(text, font) <= space;
  const isTiles = accessStyle === HomeQuickAccessStyle.Tiles;
  const twoLines = isTiles && grid.value.height >= 80;
  const slack = isTiles ? TILE_SLACK : 0;

  return items.value.map(({ name, isFile }) => {
    if (textWidth(name, font) <= space + slack) return [name];
    if (!twoLines) return [truncateMiddle(name, fits, isFile)];

    const { first, rest } = splitNameLines(name, fits);

    return [first, truncateMiddle(rest, fits, isFile)].filter(Boolean);
  });
});
</script>

<template>
  <div
    ref="body"
    class="access-body min-h-0 min-w-0 flex-1 overflow-x-hidden overflow-y-auto"
    :data-access-style="accessStyle"
    :style="fit"
  >
    <div
      class="access-items"
      :class="{
        'access-grid': accessStyle === HomeQuickAccessStyle.Tiles,
        'access-list': accessStyle === HomeQuickAccessStyle.List,
        'access-chips': accessStyle === HomeQuickAccessStyle.Chips,
      }"
    >
      <button
        v-for="(item, index) in items"
        :key="item.id"
        type="button"
        :aria-label="`Open ${item.name}`"
        :title="item.name"
        :disabled="disabled"
        class="access-item min-w-0 text-gray-900 transition-colors focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-primary dark:text-gray-100 motion-reduce:transition-none"
        @click="item.open"
      >
        <UIcon
          :name="item.icon"
          class="item-icon shrink-0 text-gray-600 dark:text-gray-400"
          :style="{ color: item.color }"
          aria-hidden="true"
        />

        <span class="item-name font-medium">
          <span v-for="(line, lineIndex) in names[index]" :key="lineIndex" class="name-line">{{
            line
          }}</span>
        </span>
      </button>
    </div>
  </div>
</template>

<style scoped>
.access-body {
  scroll-snap-type: y proximity;
  scrollbar-width: thin;
}

.access-item {
  display: flex;
  align-items: center;
  height: var(--item-height);
  scroll-snap-align: start;
}

.access-item:hover {
  background: var(--ui-bg-accented);
}

.item-name {
  display: flex;
  flex-direction: column;
  min-width: 0;
  max-width: 100%;
  font-size: var(--name-size);
}

.name-line {
  max-width: 100%;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

/* Tiles: the icon leads, with the name right under it. */
.access-grid {
  display: grid;
  grid-template-columns: repeat(var(--columns), minmax(0, 11rem));
  gap: 0.5rem;
}

.access-grid .access-item {
  flex-direction: column;
  justify-content: center;
  gap: 0.25rem;
  padding: 0.25rem 1px;
  border-radius: calc(var(--ui-radius) * 2);
  text-align: center;
  background: var(--ui-bg-elevated);
}

.access-grid .access-item:hover {
  background: var(--ui-bg-accented);
}

.access-grid .item-icon {
  --icon: clamp(1.375rem, min(var(--item-height) * 0.36, var(--item-width) * 0.36), 2.75rem);
  width: var(--icon);
  height: var(--icon);
}

.access-grid .item-name {
  align-items: center;
  line-height: 1.25;
}

.access-list {
  display: grid;
  grid-template-columns: repeat(var(--columns), minmax(0, 1fr));
  column-gap: 1rem;
}

.access-list .access-item {
  gap: 0.625rem;
  padding-inline: 0.5rem;
  border-radius: calc(var(--ui-radius) * 1.5);
  text-align: left;
}

.access-list .item-icon {
  width: 1.25rem;
  height: 1.25rem;
}

.access-chips {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
}

.access-chips .access-item {
  max-width: 100%;
  gap: 0.375rem;
  padding-inline: 0.75rem;
  border-radius: 999px;
  background: var(--ui-bg-elevated);
}

.access-chips .access-item:hover {
  background: var(--ui-bg-accented);
}

.access-chips .item-icon {
  width: 1rem;
  height: 1rem;
}
</style>
