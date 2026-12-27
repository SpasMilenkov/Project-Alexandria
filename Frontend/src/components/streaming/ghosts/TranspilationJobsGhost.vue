<script setup lang="ts">
const TITLE_WIDTHS = ["w-1/2", "w-2/5", "w-3/5", "w-1/3", "w-2/3"] as const;

const ROWS = Array.from({ length: 28 }, (_, index) => ({
  key: `jobs-ghost-${index}`,
  title: TITLE_WIDTHS[index % TITLE_WIDTHS.length],
}));
</script>

<template>
  <div class="divide-y divide-gray-200/70 dark:divide-gray-700/70">
    <div v-for="row in ROWS" :key="row.key" class="flex h-13 items-center gap-4 px-4 sm:gap-6">
      <span class="size-4 shrink-0 rounded border border-gray-200/70 dark:border-gray-700/70" />

      <span class="flex min-w-0 flex-1">
        <span class="h-3 rounded-full bg-gray-500/25" :class="row.title" />
      </span>

      <span class="hidden h-2.5 w-28 rounded-full bg-gray-500/15 sm:block" />

      <span class="flex items-center gap-2">
        <span class="size-3 rounded-full bg-gray-500/25" />
        <span class="h-2.5 w-16 rounded-full bg-gray-500/15" />
      </span>

      <span class="hidden h-2.5 w-12 rounded-full bg-gray-500/15 sm:block" />
    </div>
  </div>
</template>
