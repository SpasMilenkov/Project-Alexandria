<template>
  <div class="flex min-w-0 flex-col">
    <dt class="text-xs text-gray-600 dark:text-gray-400">{{ label }}</dt>

    <dd
      class="truncate text-sm tabular-nums text-gray-900 dark:text-gray-100"
      :class="{ 'font-semibold': emphasis, 'font-medium': !emphasis }"
    >
      <slot />
    </dd>

    <dd v-if="hint" class="truncate text-xs text-gray-500 dark:text-gray-500">{{ hint }}</dd>
  </div>
</template>

<script setup lang="ts">
// Emphasis is carried by weight alone, so the one number a reader came for stands
// out without a boxed tile adding padding to the card.
const {
  label,
  hint = undefined,
  emphasis = false,
} = defineProps<{
  label: string;
  hint?: string;
  emphasis?: boolean;
}>();
</script>
