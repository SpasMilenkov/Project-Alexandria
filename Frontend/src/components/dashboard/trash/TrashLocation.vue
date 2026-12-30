<template>
  <span class="flex min-w-0 items-center gap-1" :title="locationTitle(location)">
    <span :class="{ 'shrink-0': location.length > 0 }">{{ HOME_LABEL }}</span>

    <template v-for="(part, index) in parts" :key="part?.id ?? `gap-${index}`">
      <span aria-hidden="true">/</span>
      <span v-if="!part" class="shrink-0">…</span>
      <span
        v-else
        class="flex min-w-0 items-center gap-1"
        :class="{ 'font-medium text-gray-900 dark:text-gray-100': part.isInTrash }"
      >
        <UIcon v-if="part.isInTrash" name="i-lucide-trash-2" class="h-3 w-3 shrink-0" />
        <span class="truncate">{{ part.name }}</span>
        <span v-if="part.isInTrash" class="sr-only">(in the trash)</span>
      </span>
    </template>
  </span>
</template>

<script setup lang="ts">
import { computed } from "vue";

import type { TrashPathPart } from "@/api/trash";

import { HOME_LABEL, locationTitle, shortLocation } from "@/features/trash/presentation";

const { location } = defineProps<{ location: TrashPathPart[] }>();

const parts = computed(() => shortLocation(location));
</script>
