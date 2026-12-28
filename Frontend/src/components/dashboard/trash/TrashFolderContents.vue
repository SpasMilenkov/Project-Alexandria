<template>
  <li v-if="contents.isPending.value" class="flex justify-center py-3">
    <BlockSpinner :size="18" aria-label="Loading folder contents" class="text-gray-500" />
  </li>

  <li
    v-else-if="!contents.data.value"
    class="flex items-center justify-center gap-3 px-4 py-2.5 text-xs text-gray-600 dark:text-gray-400"
  >
    Couldn't load what's inside.
    <UButton color="neutral" variant="outline" size="xs" @click="contents.refetch()">
      Try again
    </UButton>
  </li>

  <template v-else>
    <TrashNode
      v-for="item in contents.data.value.items"
      :key="item.id"
      :item="item"
      :depth="depth"
      :selection="selection"
      :disabled="disabled"
    />

    <TrashFolderContents
      v-if="isNextShown && hasNext"
      :directory-id="directoryId"
      :depth="depth"
      :page="page + 1"
      :selection="selection"
      :disabled="disabled"
    />
    <li v-else-if="hasNext" class="flex justify-center py-2">
      <UButton color="neutral" variant="ghost" size="xs" @click="isNextShown = true">
        Show more
      </UButton>
    </li>
  </template>
</template>

<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { computed, ref } from "vue";

import type { TrashSelection } from "@/composables/useTrashSelection";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import TrashNode from "@/components/dashboard/trash/TrashNode.vue";
import { trashContents } from "@/queries/trash";

const PAGE_SIZE = 50;

const {
  directoryId,
  depth,
  page = 1,
  selection,
  disabled = false,
} = defineProps<{
  directoryId: string;
  depth: number;
  page?: number;
  selection: TrashSelection;
  disabled?: boolean;
}>();

const contents = useQuery(() => trashContents({ directoryId, page, pageSize: PAGE_SIZE }));

// Each further page is this component again, so every page keeps its own query.
const isNextShown = ref(false);
const hasNext = computed(() => contents.data.value?.hasNext ?? false);
</script>
