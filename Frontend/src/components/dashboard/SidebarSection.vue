<template>
  <div v-if="collapsed" class="flex flex-col">
    <USeparator v-if="separated" class="px-2 py-2" />

    <UNavigationMenu
      collapsed
      tooltip
      :items="menuItems"
      :aria-label="navLabel"
      orientation="vertical"
    />
  </div>

  <div v-else class="flex flex-col" :class="{ 'pt-3': separated }">
    <SidebarGroup v-model:open="open" :label="section.label" :collapsible="canClose">
      <nav :aria-label="navLabel">
        <ul class="isolate m-0 list-none p-0">
          <SidebarRow
            v-for="item in section.items"
            :key="item.to"
            :item="item"
            @toggle-pin="emit('pin', item.to)"
          />
        </ul>
      </nav>
    </SidebarGroup>

    <nav v-if="peekItems.length > 0" :aria-label="`Current ${section.label} page`">
      <ul class="isolate m-0 list-none p-0">
        <SidebarRow
          v-for="item in peekItems"
          :key="item.to"
          :item="item"
          @toggle-pin="emit('pin', item.to)"
        />
      </ul>
    </nav>
  </div>
</template>

<script setup lang="ts">
import type { NavigationMenuItem } from "@nuxt/ui";

import { computed } from "vue";
import { useRoute } from "vue-router";

import SidebarGroup from "@/components/dashboard/SidebarGroup.vue";
import SidebarRow from "@/components/dashboard/SidebarRow.vue";
import { type SidebarSection, isSidebarItemActive } from "@/features/navigation/sidebar";

const {
  section,
  collapsed = false,
  separated = false,
} = defineProps<{
  section: SidebarSection;
  collapsed?: boolean;
  /** Sets the section apart from the list above it. */
  separated?: boolean;
}>();

const emit = defineEmits<{ pin: [to: string] }>();

const open = defineModel<boolean>("open", { default: true });

const route = useRoute();

const navLabel = computed(() => `${section.label} navigation`);
// Closing a single page would leave an empty section, or the same row if it is the current page.
const canClose = computed(() => section.items.length > 1);

const menuItems = computed<NavigationMenuItem[]>(() =>
  section.items.map((item) => ({
    active: isSidebarItemActive(item, route.name),
    icon: item.icon,
    label: item.label,
    to: item.to,
  })),
);

// A closed group keeps the current page visible so the active highlight never disappears.
const peekItems = computed(() => {
  if (!canClose.value || open.value) return [];

  return section.items.filter((item) => isSidebarItemActive(item, route.name));
});
</script>
