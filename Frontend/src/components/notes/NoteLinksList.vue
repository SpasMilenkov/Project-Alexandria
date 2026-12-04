<script setup lang="ts">
import BlockSpinner from "@/components/common/BlockSpinner.vue";
import NoteLinkRow from "@/components/notes/NoteLinkRow.vue";
import { type NoteLinkRef, linkKey } from "@/features/notes/links";

// Notes, folders, tags and playlists the note links to; files it uses are listed apart. Waits
// while file links are looked up, so a file never shows here and then jumps to the files.
const { links, isSettling } = defineProps<{ links: NoteLinkRef[]; isSettling: boolean }>();
</script>

<template>
  <section aria-label="Links from this note" class="flex flex-col gap-2">
    <h3
      class="flex items-center gap-1.5 pl-2 text-xs font-semibold tracking-wide text-gray-600 uppercase dark:text-gray-400"
    >
      <UIcon name="i-lucide-link" class="h-3.5 w-3.5" aria-hidden="true" />
      Links
    </h3>

    <div v-if="isSettling" class="flex h-6 items-center px-2 text-gray-500">
      <BlockSpinner :size="14" aria-label="Loading links" />
    </div>

    <ul v-else-if="links.length > 0" class="flex flex-col gap-1.5 px-2 text-sm">
      <NoteLinkRow v-for="link in links" :key="linkKey(link)" :link="link" />
    </ul>

    <p v-else class="px-2 text-sm text-gray-600 dark:text-gray-400">
      No links yet. Type [[ to link a note, folder, tag or playlist.
    </p>
  </section>
</template>
