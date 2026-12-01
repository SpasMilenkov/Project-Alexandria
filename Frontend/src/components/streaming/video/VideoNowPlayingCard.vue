<script setup lang="ts">
import { storeToRefs } from "pinia";
import { computed, ref } from "vue";

import type { MediaFileDto } from "@/api/streaming";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import { useAppToast } from "@/composables/useAppToast";
import { useFileDownload } from "@/composables/useFileDownload";
import { shortSide } from "@/features/player/quality";
import { usePlayerStore } from "@/stores/stream-player";
import { formatPlaybackTime } from "@/utils/date-formatters";
import { logger } from "@/utils/logger";

const { file } = defineProps<{
  file: MediaFileDto;
}>();

const KBD_CLASS =
  "mr-1.5 rounded border border-gray-200 px-1.5 py-px font-sans text-[11px] text-gray-700 dark:border-gray-700 dark:text-gray-300";

const store = usePlayerStore();
const { variantTracks, playingFrom } = storeToRefs(store);
const { downloadFile } = useFileDownload();
const toast = useAppToast("files");

const downloading = ref(false);

const displayName = computed(() => file.title ?? file.fileName);

const activeQuality = computed(() => {
  const track = variantTracks.value.find((candidate) => candidate.active);
  if (!track) return null;
  return `${shortSide(track)}p`;
});

const metaText = computed(() => {
  const duration = file.duration ? formatPlaybackTime(file.duration) : null;
  const parts = [file.album ?? file.artist, file.year, duration, activeQuality.value];
  return parts.filter(Boolean).join(" · ");
});

const onDownload = async () => {
  if (downloading.value) return;

  downloading.value = true;
  try {
    await downloadFile(file.fileId);
  } catch (err) {
    logger.error("Video download failed", err);
    toast.error("Download failed", err);
  } finally {
    downloading.value = false;
  }
};
</script>

<template>
  <section
    class="rounded-xl border border-gray-200/70 px-5 py-4 frosted-glass glass-surface dark:border-gray-700/70"
    aria-label="Now playing"
  >
    <div class="flex flex-wrap items-start justify-between gap-x-6 gap-y-3">
      <div class="min-w-0 flex-[1_1_20rem]">
        <h2
          class="m-0 text-[22px] leading-tight font-semibold tracking-tight text-gray-900 dark:text-gray-100"
        >
          {{ displayName }}
        </h2>
        <p class="mt-1.5 mb-0 text-sm text-gray-600 dark:text-gray-400">{{ metaText }}</p>
        <p class="mt-0.5 mb-0 text-xs text-gray-600 dark:text-gray-400">
          Playing from {{ playingFrom }}
        </p>
      </div>

      <div class="flex items-center gap-1">
        <UButton
          :to="`/streaming/track/${file.fileId}`"
          color="neutral"
          variant="outline"
          icon="i-lucide-info"
          label="Details"
        />
        <UTooltip text="Download">
          <UButton
            color="neutral"
            variant="ghost"
            square
            class="justify-center"
            aria-label="Download"
            :disabled="downloading"
            @click="onDownload"
          >
            <BlockSpinner v-if="downloading" :size="16" />
            <UIcon v-else name="i-lucide-download" class="h-4 w-4" />
          </UButton>
        </UTooltip>
      </div>
    </div>

    <div
      class="mt-3.5 hidden flex-wrap gap-x-5 gap-y-1.5 border-t border-gray-200/70 pt-3 text-xs text-gray-600 md:flex dark:border-gray-700/70 dark:text-gray-400"
      aria-label="Keyboard shortcuts"
    >
      <span><kbd :class="KBD_CLASS">Space</kbd>Play or pause</span>
      <span><kbd :class="KBD_CLASS">←</kbd><kbd :class="KBD_CLASS">→</kbd>10 seconds</span>
      <span><kbd :class="KBD_CLASS">M</kbd>Mute</span>
      <span><kbd :class="KBD_CLASS">N</kbd>Next</span>
      <span class="hidden xl:inline"><kbd :class="KBD_CLASS">T</kbd>Theatre</span>
      <span><kbd :class="KBD_CLASS">F</kbd>Fullscreen</span>
    </div>
  </section>
</template>
