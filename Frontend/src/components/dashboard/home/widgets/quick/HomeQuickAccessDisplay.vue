<script setup lang="ts">
import { computed } from "vue";

import type { DirectorySummaryDto } from "@/api/directory";
import type { FileResult } from "@/api/file";

import { HomeQuickAccessStyle } from "@/enums/home-widget";
import { homeFileVisual } from "@/features/home/widgets/files";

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

const items = computed(() => [
  ...folders.map((folder) => ({
    id: folder.id,
    name: folder.name,
    icon: "i-lucide-folder",
    color: undefined,
    open: () => emit("openFolder", folder.id, folder.name),
  })),
  ...files.map((file) => ({
    id: file.fileId,
    name: file.fileName,
    ...homeFileVisual(file),
    open: () => emit("openFile", file),
  })),
]);
</script>

<template>
  <div class="access-body min-h-0 min-w-0 flex-1 overflow-auto" :data-access-style="accessStyle">
    <div
      class="access-items"
      :class="{
        'access-grid': accessStyle === HomeQuickAccessStyle.Tiles,
        'access-list': accessStyle === HomeQuickAccessStyle.List,
        'access-chips': accessStyle === HomeQuickAccessStyle.Chips,
      }"
    >
      <button
        v-for="item in items"
        :key="item.id"
        type="button"
        :aria-label="`Open ${item.name}`"
        :title="item.name"
        :disabled="disabled"
        class="access-item min-w-0 text-left text-gray-900 transition-colors focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-primary dark:text-gray-100 motion-reduce:transition-none"
        @click="item.open"
      >
        <UIcon
          :name="item.icon"
          class="item-icon shrink-0 text-gray-600 dark:text-gray-400"
          :style="{ color: item.color }"
          aria-hidden="true"
        />

        <span class="item-name truncate text-sm font-medium">{{ item.name }}</span>
      </button>
    </div>
  </div>
</template>

<style scoped>
.access-items {
  gap: 0.5rem;
}

.access-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(min(100%, 104px), 1fr));
  grid-auto-rows: 104px;
  align-content: start;
}

.access-item {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  border-radius: 0.75rem;
}

.access-grid .access-item {
  max-width: 176px;
  flex-direction: column;
  align-items: flex-start;
  justify-content: space-between;
  padding: 1rem;
  background: var(--ui-bg-elevated);
}

.item-icon {
  width: 1.5rem;
  height: 1.5rem;
}

.item-name {
  max-width: 100%;
}

.access-item:hover {
  background: var(--ui-bg-accented);
}

.access-list {
  display: flex;
  flex-direction: column;
  gap: 0;
}

.access-list .access-item {
  min-height: 3rem;
  padding: 0.5rem;
}

.access-list .access-item + .access-item {
  border-top: 1px solid var(--ui-border-muted);
}

.access-chips {
  display: flex;
  flex-wrap: wrap;
  align-content: flex-start;
}

.access-chips .access-item {
  max-width: 100%;
  padding: 0.5rem 1rem;
  border-radius: 999px;
  background: var(--ui-bg-elevated);
}

.access-chips .item-icon {
  width: 1rem;
  height: 1rem;
}

@container home-widget (max-width: 220px) {
  .access-grid {
    grid-template-columns: repeat(auto-fill, minmax(min(100%, 72px), 1fr));
    grid-auto-rows: 80px;
  }

  .access-grid .access-item {
    padding: 0.5rem;
  }

  .item-name {
    font-size: 0.75rem;
  }
}

@container home-widget (min-width: 480px) and (min-height: 300px) {
  .access-grid {
    grid-template-columns: repeat(auto-fill, minmax(136px, 1fr));
    grid-auto-rows: 128px;
    gap: 1rem;
  }

  .access-grid .item-icon {
    width: 2rem;
    height: 2rem;
  }
}
</style>
