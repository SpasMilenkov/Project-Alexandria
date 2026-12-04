<script setup lang="ts">
import BlockSpinner from "@/components/common/BlockSpinner.vue";
import NoteFileRow from "@/components/notes/NoteFileRow.vue";
import { type NoteLinkRef, linkKey } from "@/features/notes/links";

// Pictures, documents and media the note links to or embeds, with the folder each is kept in.
const { files, isSettling } = defineProps<{ files: NoteLinkRef[]; isSettling: boolean }>();
</script>

<template>
  <section aria-label="Files in this note" class="flex flex-col gap-2">
    <h3
      class="flex items-center gap-1.5 pl-2 text-xs font-semibold tracking-wide text-gray-600 uppercase dark:text-gray-400"
    >
      <UIcon name="i-lucide-paperclip" class="h-3.5 w-3.5" aria-hidden="true" />
      Files
    </h3>

    <div v-if="isSettling" class="flex h-6 items-center px-2 text-gray-500">
      <BlockSpinner :size="14" aria-label="Loading files" />
    </div>

    <ul v-else-if="files.length > 0" class="flex flex-col gap-2 px-2 text-sm">
      <NoteFileRow v-for="file in files" :key="linkKey(file)" :link="file" />
    </ul>

    <p v-else class="px-2 text-sm text-gray-600 dark:text-gray-400">
      No files yet. Paste or drop one into the note, or use Insert › Upload file.
    </p>
  </section>
</template>
