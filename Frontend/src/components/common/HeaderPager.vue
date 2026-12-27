<script setup lang="ts">
import { computed, watch } from "vue";

/** Page controls for a pinned page header. The page root has to be the `@container`. */
const { total, pageSize, label } = defineProps<{
  total: number;
  pageSize: number;
  label: string;
}>();

const page = defineModel<number>("page", { required: true });

const pageCount = computed(() => Math.ceil(total / pageSize));

// Rows can leave the list while its last page is open, which would strand people on an empty
// page. A total of 0 is left alone because it is also what a page still loading reports.
watch(pageCount, (count) => {
  if (count > 0 && page.value > count) page.value = count;
});
</script>

<template>
  <div v-if="pageCount > 1" class="shrink-0">
    <UPagination
      v-model:page="page"
      :total="total"
      :items-per-page="pageSize"
      :sibling-count="1"
      size="sm"
      color="neutral"
      variant="ghost"
      active-color="primary"
      active-variant="subtle"
      :aria-label="label"
      class="hidden @3xl:block"
    />

    <!-- The page numbers do not fit beside a title on a phone. -->
    <nav class="flex items-center gap-1 @3xl:hidden" :aria-label="label">
      <UButton
        icon="i-lucide-chevron-left"
        color="neutral"
        variant="ghost"
        square
        class="size-9 justify-center"
        aria-label="Previous page"
        :disabled="page <= 1"
        @click="page--"
      />
      <span
        class="whitespace-nowrap text-sm tabular-nums text-gray-600 dark:text-gray-400"
        role="status"
      >
        {{ page }} / {{ pageCount }}
      </span>
      <UButton
        icon="i-lucide-chevron-right"
        color="neutral"
        variant="ghost"
        square
        class="size-9 justify-center"
        aria-label="Next page"
        :disabled="page >= pageCount"
        @click="page++"
      />
    </nav>
  </div>
</template>
