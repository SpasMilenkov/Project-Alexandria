<script setup lang="ts">
import type { NavigationMenuItem } from "@nuxt/ui";

import { computed, useId } from "vue";
import { useRoute } from "vue-router";

import SidebarGroup from "@/components/dashboard/SidebarGroup.vue";
import SidebarRow from "@/components/dashboard/SidebarRow.vue";
import { useListReorder } from "@/composables/useListReorder";
import { type SidebarItem, isSidebarItemActive } from "@/features/navigation/sidebar";

const { items, collapsed = false } = defineProps<{
  items: SidebarItem[];
  collapsed?: boolean;
}>();

const emit = defineEmits<{ unpin: [to: string]; reorder: [order: string[]] }>();

const open = defineModel<boolean>("open", { default: true });

const route = useRoute();
const hintId = useId();

const { list, dragging, dropTarget, announcement, start, keyboard } = useListReorder<string>({
  keys: () => items.map((item) => item.to),
  reorder: (order) => emit("reorder", order),
  label: (to) => items.find((item) => item.to === to)?.label ?? "Page",
});

const railItems = computed<NavigationMenuItem[]>(() =>
  items.map((item) => ({
    active: isSidebarItemActive(item, route.name),
    icon: item.icon,
    label: item.label,
    to: item.to,
  })),
);

// Like the other groups, a single page always shows, and a closed group keeps the current one.
const canClose = computed(() => items.length > 1);
const peekItems = computed(() => {
  if (!canClose.value || open.value) return [];

  return items.filter((item) => isSidebarItemActive(item, route.name));
});

// A finger on a row has to be able to scroll the sidebar.
const onPointerDown = (item: SidebarItem, event: PointerEvent) => {
  if (event.pointerType === "mouse") start(item.to, event);
};

// Without Alt the arrow keys scroll the sidebar, as they do on every other row.
const onKeydown = (item: SidebarItem, event: KeyboardEvent) => {
  if (event.altKey && event.key.startsWith("Arrow")) keyboard(item.to, event);
};

const showsDropLine = (item: SidebarItem) =>
  dragging.value !== null && dropTarget.value?.key === item.to && dragging.value !== item.to;
</script>

<template>
  <UNavigationMenu
    v-if="collapsed"
    collapsed
    tooltip
    :items="railItems"
    aria-label="Pinned pages"
    orientation="vertical"
  />

  <div v-else class="flex flex-col">
    <SidebarGroup v-model:open="open" label="Pinned" :collapsible="canClose">
      <p :id="hintId" class="sr-only">
        Drag to reorder, or hold Alt and press the Up or Down arrow.
      </p>
      <p role="status" class="sr-only">{{ announcement }}</p>

      <nav aria-label="Pinned pages">
        <!-- The padding keeps the panel from cutting off the drop line at either end. -->
        <ul ref="list" class="isolate m-0 list-none px-0 py-px">
          <SidebarRow
            v-for="item in items"
            :key="item.to"
            :item="item"
            pinned
            :hint="items.length > 1 ? hintId : undefined"
            :data-reorder-item="item.to"
            :class="{ 'cursor-grabbing opacity-50 [&_a]:cursor-grabbing': dragging === item.to }"
            @pointerdown="onPointerDown(item, $event)"
            @keydown="onKeydown(item, $event)"
            @dragstart.prevent
            @toggle-pin="emit('unpin', item.to)"
          >
            <span
              v-if="showsDropLine(item)"
              class="pointer-events-none absolute inset-x-0 h-0.5 rounded-full bg-primary"
              :class="dropTarget?.after ? '-bottom-px' : '-top-px'"
              data-drop-line
            />
          </SidebarRow>
        </ul>
      </nav>
    </SidebarGroup>

    <nav v-if="peekItems.length > 0" aria-label="Current pinned page">
      <ul class="isolate m-0 list-none p-0">
        <SidebarRow
          v-for="item in peekItems"
          :key="item.to"
          :item="item"
          pinned
          @toggle-pin="emit('unpin', item.to)"
        />
      </ul>
    </nav>
  </div>
</template>
