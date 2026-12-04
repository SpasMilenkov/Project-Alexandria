<script setup lang="ts">
import { computed } from "vue";

import LinkTargetName from "@/components/notes/LinkTargetName.vue";
import { SNIPPET_LINK_CLASS, snippetParts } from "@/features/notes/backlinks";

// Full class literals, so Tailwind sees each clamp at build time.
const CLAMP = {
  2: "line-clamp-2",
  4: "line-clamp-4",
} as const;

// Quoted note text: the line a link sits on, or a note's opening lines on its card. Line breaks
// in it are kept.
const { snippet, lines = 2 } = defineProps<{ snippet: string; lines?: keyof typeof CLAMP }>();

const parts = computed(() => snippetParts(snippet));
</script>

<template>
  <p
    class="text-sm whitespace-pre-line wrap-break-word text-gray-600 dark:text-gray-400"
    :class="CLAMP[lines]"
  >
    <template v-for="(part, index) in parts" :key="index">
      <span v-if="part.type === 'text'">{{ part.text }}</span>

      <span v-else-if="part.label" :class="SNIPPET_LINK_CLASS">{{ part.label }}</span>

      <LinkTargetName v-else :link="part.ref" />
    </template>
  </p>
</template>
