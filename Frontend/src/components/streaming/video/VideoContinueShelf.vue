<script setup lang="ts">
import type { MediaFileDto } from "@/api/streaming";
import type { VideoResumeCandidate } from "@/features/player/video-resume";

import VideoContinueCard from "./VideoContinueCard.vue";

const { candidates } = defineProps<{
  candidates: VideoResumeCandidate[];
}>();

const emit = defineEmits<{
  select: [file: MediaFileDto];
}>();
</script>

<template>
  <section
    class="rounded-xl border border-gray-200/70 p-4 frosted-glass glass-surface dark:border-gray-700/70"
    aria-label="Continue watching"
  >
    <div class="mb-3 flex items-baseline gap-2.5 px-1.5">
      <h2 class="m-0 text-[15px] font-semibold text-gray-900 dark:text-gray-100">
        Continue watching
      </h2>
    </div>

    <div class="grid grid-cols-[repeat(auto-fill,minmax(15rem,1fr))] gap-2">
      <VideoContinueCard
        v-for="candidate in candidates"
        :key="candidate.file.fileId"
        :file="candidate.file"
        :position-seconds="candidate.positionSeconds ?? 0"
        @select="emit('select', $event)"
      />
    </div>
  </section>
</template>
