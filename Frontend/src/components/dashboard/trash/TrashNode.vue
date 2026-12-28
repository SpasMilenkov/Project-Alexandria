<template>
  <li>
    <div
      class="flex min-h-12 items-center gap-3 px-4 py-2 transition-colors duration-150 lg:grid lg:gap-4"
      :class="[TRASH_COLUMNS, rowClass]"
      @click="handleToggle"
    >
      <div class="flex min-w-0 flex-1 items-center gap-3" :style="indentStyle">
        <button
          type="button"
          role="checkbox"
          :aria-checked="ariaChecked"
          :aria-label="item.name"
          :disabled="isLocked"
          class="flex h-4 w-4 shrink-0 items-center justify-center rounded-sm border transition-colors duration-150 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary"
          :class="checkboxClass"
          @click.stop="handleToggle"
        >
          <UIcon v-if="checkIcon" :name="checkIcon" class="h-3 w-3" />
        </button>

        <UButton
          v-if="canExpand"
          color="neutral"
          variant="ghost"
          size="xs"
          square
          class="-mx-1 justify-center"
          :aria-expanded="isExpanded"
          :aria-label="`Show what's in ${item.name}`"
          @click.stop="isExpanded = !isExpanded"
        >
          <UIcon
            name="i-lucide-chevron-right"
            class="h-4 w-4 transition-transform duration-150"
            :class="{ 'rotate-90': isExpanded }"
          />
        </UButton>
        <span v-else class="w-4 shrink-0" aria-hidden="true" />

        <UIcon :name="icon" class="h-5 w-5 shrink-0 text-gray-600 dark:text-gray-400" />

        <div class="min-w-0 flex-1">
          <p
            class="truncate text-sm font-medium text-gray-900 dark:text-gray-100"
            :title="item.name"
          >
            {{ item.name }}
          </p>
          <p
            class="truncate text-xs text-gray-600 dark:text-gray-400"
            :class="{ 'lg:hidden': !item.isDirectory }"
          >
            {{ detail }}
          </p>
          <div v-if="isTopLevel" class="text-xs text-gray-600 lg:hidden dark:text-gray-400">
            <TrashLocation :location="item.location" />
          </div>
        </div>
      </div>

      <div class="hidden min-w-0 text-sm text-gray-600 lg:block dark:text-gray-400">
        <TrashLocation v-if="isTopLevel" :location="item.location" />
      </div>

      <span
        class="hidden text-right text-xs tabular-nums text-gray-600 lg:block dark:text-gray-400"
      >
        <time
          v-if="isTopLevel"
          :datetime="item.deletedAt"
          :title="formatCalendarDate(item.deletedAt)"
        >
          {{ formatTimeAgo(item.deletedAt) }}
        </time>
      </span>

      <span class="shrink-0 text-right text-xs tabular-nums" :class="daysClass">
        <template v-if="isTopLevel">
          {{ formatCount(remainingDays, "day") }}<span class="lg:sr-only"> left</span>
        </template>
      </span>

      <span
        class="hidden text-right text-xs tabular-nums text-gray-600 lg:block dark:text-gray-400"
      >
        {{ formatBytes(item.size) }}
      </span>
    </div>

    <ul
      v-if="isExpanded && canExpand"
      :aria-label="`Inside ${item.name}`"
      class="divide-y divide-gray-200/70 border-t border-gray-200/70 dark:divide-gray-700/70 dark:border-gray-700/70"
    >
      <TrashFolderContents
        :directory-id="item.id"
        :depth="depth + 1"
        :selection="selection"
        :disabled="disabled"
      />
    </ul>
  </li>
</template>

<script setup lang="ts">
import { computed, ref } from "vue";

import type { TrashItem } from "@/api/trash";
import type { TrashSelection } from "@/composables/useTrashSelection";

import TrashFolderContents from "@/components/dashboard/trash/TrashFolderContents.vue";
import TrashLocation from "@/components/dashboard/trash/TrashLocation.vue";
import { TRASH_COLUMNS } from "@/features/trash/columns";
import { contentsLabel, daysLeft, isExpiring } from "@/features/trash/presentation";
import { formatCount } from "@/utils/count";
import { formatCalendarDate, formatTimeAgo } from "@/utils/date-formatters";
import { getFileIcon } from "@/utils/files/icons";
import { formatBytes } from "@/utils/size";

const INDENT_REM = 1.75;

const {
  item,
  depth = 0,
  selection,
  disabled = false,
} = defineProps<{
  item: TrashItem;
  depth?: number;
  selection: TrashSelection;
  disabled?: boolean;
}>();

const isExpanded = ref(false);

// Everything inside a folder shares its place and dates, so only the outer row shows them.
const isTopLevel = computed(() => depth === 0);
const canExpand = computed(
  () => item.isDirectory && (item.fileCount > 0 || item.directoryCount > 0),
);

const checkState = computed(() => selection.stateOf(item));
const isLocked = computed(() => disabled || selection.isIncluded(item));

const ariaChecked = computed(() => {
  if (checkState.value === "mixed") return "mixed";

  return checkState.value === "checked";
});

const checkIcon = computed(() => {
  if (checkState.value === "checked") return "i-lucide-check";
  if (checkState.value === "mixed") return "i-lucide-minus";

  return null;
});

const checkboxClass = computed(() => {
  if (checkState.value === "unchecked") return "border-gray-400 dark:border-gray-500";
  if (isLocked.value) return "border-primary/50 bg-primary/50 text-white";

  return "border-primary bg-primary text-white";
});

const rowClass = computed(() => {
  const wash = checkState.value === "checked" ? "bg-primary/5" : "";
  if (isLocked.value) return wash;

  return `cursor-pointer ${wash || "hover:bg-gray-900/5 dark:hover:bg-white/5"}`;
});

const icon = computed(() => (item.isDirectory ? "i-lucide-folder" : getFileIcon(item.name)));
const detail = computed(() => (item.isDirectory ? contentsLabel(item) : formatBytes(item.size)));

const remainingDays = computed(() => daysLeft(item));
const daysClass = computed(() =>
  isExpiring(item)
    ? "font-medium text-amber-700 dark:text-amber-400"
    : "text-gray-600 dark:text-gray-400",
);

const indentStyle = computed(() => ({ paddingLeft: `${depth * INDENT_REM}rem` }));

const handleToggle = () => {
  if (isLocked.value) return;

  selection.toggle(item);
};
</script>
