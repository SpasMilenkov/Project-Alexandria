<script setup lang="ts">
import { useQuery, useQueryCache } from "@pinia/colada";
import { computed, onBeforeUnmount, watch } from "vue";

import type { PreviewResultDto } from "@/api/file";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import { atPdfPage } from "@/features/notes/deep-links";
import { localPreviewUrl } from "@/features/notes/local-previews";
import { FILES_QUERY_KEYS, getPreviewByVersion } from "@/queries/files";

// A missing preview is asked for again about two minutes in all, then left until the note is
// reopened. The gaps grow so a note full of files that never get a preview stays well inside the
// server's request limit.
const ASK_AGAIN_DELAYS_MS = [2000, 4000, 8000, 15_000, 30_000, 30_000, 30_000];

// The same preview the file drawer shows, sized for a note: a picture, or a PDF at a page.
const { fileId, versionId, mimeType, name, page, kind } = defineProps<{
  fileId: string;
  versionId: string;
  mimeType: string;
  name: string;
  page: number | null;
  kind: "image" | "pdf";
}>();

const queryCache = useQueryCache();

// Reading the cached entry keeps an empty answer on the short stale window, as in the drawer.
const { data, isPending, refetch } = useQuery(() =>
  getPreviewByVersion({
    cached: queryCache.getQueryData<PreviewResultDto>(
      FILES_QUERY_KEYS.previewByVersion(fileId, versionId),
    ),
    fileId,
    mimeType,
    versionId,
  }),
);

const previewUrl = computed(() => data.value?.previewUrl ?? null);
const pdfSrc = computed(() => atPdfPage(previewUrl.value ?? "", page));

// A picture uploaded from this tab shows from its own bytes until the server's preview exists.
const imageSrc = computed(() => {
  if (kind !== "image") return null;

  return previewUrl.value ?? localPreviewUrl(fileId);
});

let askTimer: ReturnType<typeof setTimeout> | undefined = undefined;
let asked = 0;
let unmounted = false;

const stopAsking = () => {
  clearTimeout(askTimer);
  askTimer = undefined;
};

const askAgainLater = () => {
  stopAsking();

  const delay = ASK_AGAIN_DELAYS_MS[asked];

  if (delay === undefined) return;

  askTimer = setTimeout(async () => {
    askTimer = undefined;
    asked += 1;
    await refetch();

    if (!unmounted && !previewUrl.value) askAgainLater();
  }, delay);
};

watch(
  () => [isPending.value, previewUrl.value] as const,
  ([pending, url]) => {
    if (pending || url) {
      stopAsking();
      return;
    }

    if (!askTimer) askAgainLater();
  },
  { immediate: true },
);

watch(
  () => versionId,
  () => {
    asked = 0;
  },
);

onBeforeUnmount(() => {
  unmounted = true;
  stopAsking();
});
</script>

<template>
  <span v-if="isPending && !imageSrc" class="flex h-32 items-center justify-center text-gray-500">
    <BlockSpinner :size="20" aria-label="Loading preview" />
  </span>

  <img
    v-else-if="imageSrc"
    :src="imageSrc"
    :alt="name"
    loading="lazy"
    class="mx-auto block max-h-[28rem] w-auto max-w-full rounded-md object-contain"
  />

  <!-- Keyed by page, since the PDF viewer reads the fragment only when it loads. -->
  <embed
    v-else-if="previewUrl"
    :key="pdfSrc"
    :src="pdfSrc"
    type="application/pdf"
    class="block h-[32rem] w-full rounded-md"
  />

  <span v-else class="block px-1 py-4 text-sm text-gray-600 dark:text-gray-400">
    No preview yet. It shows up once the file has been processed.
  </span>
</template>
