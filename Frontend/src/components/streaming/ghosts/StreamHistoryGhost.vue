<script setup lang="ts">
const TITLE_WIDTHS = ["w-3/5", "w-2/5", "w-1/2", "w-2/3", "w-1/3"] as const;

const ROWS = Array.from({ length: 24 }, (_, index) => ({
  key: `history-ghost-${index}`,
  title: TITLE_WIDTHS[index % TITLE_WIDTHS.length],
}));
</script>

<template>
  <div class="divide-y divide-gray-200/70 dark:divide-gray-700/70">
    <div v-for="row in ROWS" :key="row.key" class="flex h-13 items-center gap-4 px-4 sm:gap-6">
      <span class="flex min-w-0 flex-1 items-center gap-3">
        <span class="size-9 shrink-0 rounded-md bg-gray-500/15" />

        <span class="flex min-w-0 flex-1 flex-col gap-1.5">
          <span class="h-3 rounded-full bg-gray-500/25" :class="row.title" />
          <span class="h-2.5 w-24 rounded-full bg-gray-500/15" />
        </span>
      </span>

      <span class="hidden h-2.5 w-28 shrink-0 rounded-full bg-gray-500/15 sm:block" />
      <span class="hidden h-2.5 w-12 shrink-0 rounded-full bg-gray-500/15 sm:block" />
      <span class="h-2.5 w-12 shrink-0 rounded-full bg-gray-500/15" />
    </div>
  </div>
</template>
