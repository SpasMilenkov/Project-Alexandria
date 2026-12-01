<template>
  <ul :class="sizing.list">
    <li
      v-for="requirement in requirements"
      :key="requirement.label"
      class="flex items-center transition-colors duration-200"
      :class="[sizing.item, requirement.met ? MET_TEXT : STRENGTH_IDLE_TEXT]"
    >
      <span
        class="flex shrink-0 items-center justify-center rounded-full transition-colors duration-200"
        :class="[sizing.badge, requirement.met ? MET_BADGE : UNMET_BADGE]"
      >
        <UIcon
          :name="requirement.met ? 'i-lucide-check' : 'i-lucide-minus'"
          :class="sizing.icon"
        />
      </span>

      {{ requirement.label }}
    </li>
  </ul>
</template>

<script setup lang="ts">
import { computed } from "vue";

import { type PasswordRequirement, STRENGTH_IDLE_TEXT } from "@/features/password/strength";

const { requirements, size = "sm" } = defineProps<{
  requirements: PasswordRequirement[];
  size?: "sm" | "md";
}>();

const MET_TEXT = "text-green-600 dark:text-green-400";
const MET_BADGE = "bg-green-100 dark:bg-green-900/30";
const UNMET_BADGE = "bg-gray-100 dark:bg-white/5";

const SIZES = {
  md: { badge: "size-6", icon: "size-3.5", item: "gap-3 text-sm", list: "space-y-3" },
  sm: {
    badge: "size-4",
    icon: "size-2.5",
    item: "gap-2 text-xs",
    list: "grid grid-cols-2 gap-x-6 gap-y-2",
  },
} as const;

const sizing = computed(() => SIZES[size]);
</script>
