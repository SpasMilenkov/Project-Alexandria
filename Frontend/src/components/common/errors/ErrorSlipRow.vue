<script setup lang="ts">
// Stacked rows put the label above the value, for values too long to share a line with it.
const { label, stacked = false } = defineProps<{ label: string; stacked?: boolean }>();

defineSlots<{ default: () => unknown }>();
</script>

<template>
  <div
    class="grid py-4 text-sm"
    :class="
      stacked ? 'gap-2' : 'grid-cols-[6.5rem_minmax(0,1fr)] gap-4 sm:grid-cols-[8rem_minmax(0,1fr)]'
    "
  >
    <dt class="text-gray-600 dark:text-gray-400">{{ label }}</dt>

    <dd class="min-w-0 text-gray-900 dark:text-gray-100">
      <slot />
    </dd>
  </div>
</template>
