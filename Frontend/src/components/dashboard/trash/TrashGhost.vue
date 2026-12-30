<script setup lang="ts">
import { TRASH_COLUMNS } from "@/features/trash/columns";

const TITLE_WIDTHS = ["w-2/5", "w-1/2", "w-1/3", "w-3/5", "w-1/4"] as const;

const ROWS = Array.from({ length: 20 }, (_, index) => ({
  key: `trash-ghost-${index}`,
  title: TITLE_WIDTHS[index % TITLE_WIDTHS.length],
}));
</script>

<template>
  <div class="divide-y divide-gray-200/70 dark:divide-gray-700/70">
    <div
      v-for="row in ROWS"
      :key="row.key"
      class="flex min-h-12 items-center gap-3 px-4 py-2 lg:grid lg:gap-4"
      :class="TRASH_COLUMNS"
    >
      <span class="flex min-w-0 flex-1 items-center gap-3">
        <span
          class="size-4 shrink-0 rounded-sm border border-gray-300/70 dark:border-gray-600/70"
        />
        <span class="w-4 shrink-0" />
        <span class="size-5 shrink-0 rounded bg-gray-500/15" />

        <span class="flex min-w-0 flex-1 flex-col gap-1.5">
          <span class="h-3 rounded-full bg-gray-500/25" :class="row.title" />
          <span class="h-2.5 w-16 rounded-full bg-gray-500/15" />
        </span>
      </span>

      <span class="hidden h-2.5 w-32 rounded-full bg-gray-500/15 lg:block" />
      <span class="hidden h-2.5 w-16 justify-self-end rounded-full bg-gray-500/15 lg:block" />
      <span class="h-2.5 w-12 shrink-0 justify-self-end rounded-full bg-gray-500/15" />
      <span class="hidden h-2.5 w-12 justify-self-end rounded-full bg-gray-500/15 lg:block" />
    </div>
  </div>
</template>
