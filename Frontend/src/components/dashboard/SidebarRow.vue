<script setup lang="ts">
import { computed } from "vue";
import { RouterLink, useRoute } from "vue-router";

import { type SidebarItem, isSidebarItemActive } from "@/features/navigation/sidebar";

const { item, pinned = false } = defineProps<{
  item: SidebarItem;
  pinned?: boolean;
  /** Id of the text that explains how to move this row. */
  hint?: string;
}>();

const emit = defineEmits<{ togglePin: [] }>();

const route = useRoute();

const isActive = computed(() => isSidebarItemActive(item, route.name));
const pinLabel = computed(() => `${pinned ? "Unpin" : "Pin"} ${item.label}`);

const linkClass = computed(() => {
  if (isActive.value) return "text-primary before:bg-elevated";

  return "text-muted transition-colors before:transition-colors group-hover/row:text-highlighted group-hover/row:before:bg-elevated/50";
});

const iconClass = computed(() => {
  if (isActive.value) return "text-primary";

  return "text-dimmed transition-colors group-hover/row:text-default";
});
</script>

<!-- A menu row that looks like the ones of UNavigationMenu, which cannot hold a second button
     next to the link. -->
<template>
  <li class="group/row relative min-w-0" :data-sidebar-page="item.to">
    <RouterLink
      :to="item.to"
      class="relative flex w-full items-center gap-1.5 px-2.5 py-1.5 text-sm font-medium outline-none select-none group-hover/row:pe-9 group-has-[:focus-visible]/row:pe-9 before:absolute before:inset-x-0 before:inset-y-px before:z-[-1] before:rounded-md before:outline-primary/25 focus-visible:before:outline-3 pointer-coarse:pe-9"
      :class="linkClass"
      :aria-current="isActive ? 'page' : undefined"
      :aria-describedby="hint"
      :data-reorder-handle="pinned ? item.to : undefined"
    >
      <UIcon :name="item.icon" class="size-5 shrink-0" :class="iconClass" />
      <span class="truncate">{{ item.label }}</span>
    </RouterLink>

    <button
      type="button"
      class="absolute end-1 top-1/2 flex size-6 -translate-y-1/2 cursor-pointer items-center justify-center rounded-md text-gray-500 opacity-0 transition-[color,background-color,opacity] group-hover/row:opacity-100 hover:bg-black/5 hover:text-gray-900 focus-visible:opacity-100 focus-visible:outline-2 focus-visible:outline-primary pointer-coarse:opacity-100 dark:text-gray-400 dark:hover:bg-white/10 dark:hover:text-gray-100"
      :aria-label="pinLabel"
      :title="pinLabel"
      @pointerdown.stop
      @click="emit('togglePin')"
    >
      <UIcon v-if="pinned" name="i-lucide-pin-off" class="size-3.5" />
      <UIcon v-else name="i-lucide-pin" class="size-3.5" />
    </button>

    <slot />
  </li>
</template>
