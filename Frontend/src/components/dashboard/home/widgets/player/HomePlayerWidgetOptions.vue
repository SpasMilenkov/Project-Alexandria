<script setup lang="ts">
import type { HomePlayerOptions } from "@/types/home";

import HomeStylePicker from "@/components/dashboard/home/options/HomeStylePicker.vue";
import HomePlayerRecord from "@/components/dashboard/home/widgets/player/HomePlayerRecord.vue";
import { HomePlayerStyle } from "@/enums/home-widget";
import { HOME_PLAYER_STYLES, type HomeOptionsSection } from "@/features/home/editor/styles";
import { generatedCover } from "@/features/media/generated-cover";

const SAMPLE_COVER = generatedCover("player");

const { options, section = "all" } = defineProps<{
  options: HomePlayerOptions;
  section?: HomeOptionsSection;
}>();

const emit = defineEmits<{ change: [options: Partial<HomePlayerOptions>] }>();
</script>

<template>
  <UFormField
    v-if="section !== 'options'"
    label="Player style"
    description="Each player can have its own look."
  >
    <HomeStylePicker
      label="Player style"
      :styles="HOME_PLAYER_STYLES"
      :selected="options.playerStyle"
      @select="emit('change', { playerStyle: $event })"
    >
      <template #preview="{ value }">
        <div
          class="flex h-20 w-24 shrink-0 items-stretch overflow-hidden rounded-lg"
          :style="{ background: SAMPLE_COVER.base }"
          aria-hidden="true"
        >
          <div
            v-if="value === HomePlayerStyle.Vinyl"
            class="flex w-16 shrink-0 items-center justify-center"
          >
            <HomePlayerRecord
              class="size-12"
              :src="null"
              :loaded="false"
              :spinning="false"
              icon="i-lucide-music"
            />
          </div>

          <span v-else class="w-14 shrink-0" :style="{ background: SAMPLE_COVER.background }" />

          <span class="flex min-w-0 flex-1 flex-col justify-center gap-1.5 px-1.5">
            <span class="h-1 w-full rounded-full bg-white dark:bg-white" />
            <span class="h-0.5 w-3/4 rounded-full bg-gray-300 dark:bg-gray-300" />
            <UIcon name="i-lucide-play" class="size-5 icon-solid text-white dark:text-white" />
          </span>
        </div>
      </template>
    </HomeStylePicker>
  </UFormField>
</template>
