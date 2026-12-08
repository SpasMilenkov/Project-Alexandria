<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { computed } from "vue";

import type { NoteLinkRef } from "@/features/notes/links";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import { useOpenLinkTarget } from "@/composables/useOpenLinkTarget";
import { linkStateLabel, linkTargetIcon, linkTargetName } from "@/features/notes/link-targets";
import { directoryById } from "@/queries/directories";
import { getLinkTarget } from "@/queries/links";
import { getFileTypeReadable } from "@/utils/files/mimetype";

// A file the note links to or embeds: its name, type and the folder it is kept in.
const { link } = defineProps<{ link: NoteLinkRef }>();

const { data: target, isPending } = useQuery(() => getLinkTarget({ id: link.id, kind: link.kind }));

const folderId = computed(() => target.value?.directoryId ?? null);

const { data: folder } = useQuery(() => ({
  ...directoryById({ id: folderId.value ?? "" }),
  enabled: folderId.value !== null,
}));

const { hrefFor, open } = useOpenLinkTarget();

const href = computed(() => hrefFor(target.value));
const icon = computed(() => linkTargetIcon(link.kind, target.value));
const stateLabel = computed(() => linkStateLabel(target.value));
const name = computed(
  () => (target.value ? linkTargetName(target.value) : null) ?? "Unavailable file",
);

const typeLabel = computed(() => {
  const mimeType = target.value?.mimeType;

  if (!mimeType) return null;

  return getFileTypeReadable(mimeType, target.value?.name ?? undefined);
});

const folderLabel = computed(() => {
  if (folderId.value === null) return "Home";

  return folder.value?.directory.name ?? "Folder";
});

const folderRoute = computed(() => {
  if (folderId.value) return { name: "dashboard", params: { dirId: folderId.value } };

  return { name: "dashboard" };
});

// Plain clicks open the file in the app; modified clicks keep the browser's own handling.
const follow = (event: MouseEvent) => {
  if (event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return;

  event.preventDefault();
  open(target.value);
};
</script>

<template>
  <li class="flex min-w-0 items-start gap-2">
    <div v-if="isPending" class="flex h-5 items-center text-gray-500">
      <BlockSpinner :size="14" aria-label="Loading file" />
    </div>

    <template v-else>
      <UIcon
        :name="icon"
        class="mt-0.5 h-4 w-4 shrink-0 text-gray-500 dark:text-gray-500"
        aria-hidden="true"
      />

      <span class="flex min-w-0 flex-1 flex-col">
        <a
          v-if="href"
          :href="href"
          :title="name"
          class="min-w-0 truncate rounded-xs text-gray-900 hover:underline focus-visible:outline-2 focus-visible:outline-primary dark:text-gray-100"
          :class="{ 'line-through': stateLabel !== null }"
          @click="follow"
        >
          {{ name }}
        </a>

        <span v-else class="min-w-0 truncate text-gray-600 dark:text-gray-400">{{ name }}</span>

        <span class="flex min-w-0 items-center gap-1 text-xs text-gray-500 dark:text-gray-500">
          <RouterLink
            :to="folderRoute"
            :title="`In ${folderLabel}`"
            class="min-w-0 truncate rounded-xs hover:underline focus-visible:outline-2 focus-visible:outline-primary"
          >
            {{ folderLabel }}
          </RouterLink>

          <span v-if="stateLabel" class="shrink-0">· {{ stateLabel }}</span>
          <span v-else-if="typeLabel" class="shrink-0">· {{ typeLabel }}</span>
        </span>
      </span>
    </template>
  </li>
</template>
