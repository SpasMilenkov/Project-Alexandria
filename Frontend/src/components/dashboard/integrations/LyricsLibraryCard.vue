<template>
  <section
    class="flex flex-col overflow-hidden rounded-[14px] border border-gray-200/70 frosted-glass glass-surface dark:border-gray-700/70"
    aria-labelledby="lyrics-library-title"
  >
    <header
      class="flex items-center gap-2 border-b border-gray-200/70 px-4 py-3 sm:px-5 dark:border-gray-700/70"
    >
      <UIcon name="i-lucide-library" class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400" />
      <h2 id="lyrics-library-title" class="text-sm font-semibold text-gray-900 dark:text-gray-100">
        Lyrics library
      </h2>
      <InfoHint title="Lyrics library" icon="i-lucide-library">
        Each song is looked up with the lyrics sources. No match means no source had lyrics for it.
      </InfoHint>
    </header>

    <div v-if="loading" class="flex items-center justify-center py-10">
      <BlockSpinner :size="24" aria-label="Loading the lyrics library" class="text-gray-500" />
    </div>

    <template v-else>
      <div class="flex flex-col gap-3 px-4 py-4 sm:px-5">
        <div
          v-if="total > 0"
          class="flex h-2.5 gap-0.5 overflow-hidden rounded-full"
          role="img"
          :aria-label="barLabel"
        >
          <span
            v-for="segment in visibleSegments"
            :key="segment.label"
            class="h-full first:rounded-l-full last:rounded-r-full"
            :style="{ backgroundColor: segment.color, flexGrow: segment.count }"
          />
        </div>

        <ul class="flex flex-wrap gap-x-6 gap-y-2">
          <li
            v-for="segment in segments"
            :key="segment.label"
            class="flex items-center gap-2 text-xs"
            data-lyrics-segment
          >
            <span
              class="h-2 w-2 shrink-0 rounded-full"
              :style="{ backgroundColor: segment.color }"
            />
            <span class="text-gray-600 dark:text-gray-400">{{ segment.label }}</span>
            <span class="font-semibold tabular-nums text-gray-900 dark:text-gray-100">
              {{ formatNumber(segment.count) }}
            </span>
          </li>
        </ul>
      </div>

      <div class="border-t border-gray-200/70 dark:border-gray-700/70">
        <h3 class="px-4 pt-3 text-xs font-medium text-gray-600 sm:px-5 dark:text-gray-400">
          Sources
        </h3>

        <p
          v-if="providers.length === 0"
          class="flex items-center gap-2 px-4 py-3 text-sm text-gray-600 sm:px-5 dark:text-gray-400"
        >
          <UIcon name="i-lucide-search" class="h-4 w-4 shrink-0 text-gray-500" />
          No lyrics found yet
        </p>

        <ul v-else class="divide-y divide-gray-100/50 dark:divide-gray-800/50">
          <li
            v-for="provider in providers"
            :key="provider.label"
            class="flex items-center gap-2 px-4 py-2.5 sm:px-5"
            data-lyrics-provider
          >
            <span class="truncate text-sm text-gray-900 dark:text-gray-100">
              {{ provider.label }}
            </span>
            <span
              v-if="provider.failed > 0"
              class="shrink-0 text-xs tabular-nums text-red-600 dark:text-red-400"
            >
              {{ formatNumber(provider.failed) }} failed
            </span>
            <span
              class="ml-auto shrink-0 text-sm font-semibold tabular-nums text-gray-900 dark:text-gray-100"
            >
              {{ formatNumber(provider.total) }}
            </span>
          </li>
        </ul>
      </div>
    </template>
  </section>
</template>

<script setup lang="ts">
import { computed } from "vue";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import InfoHint from "@/components/common/InfoHint.vue";
import { useTheme } from "@/composables/useTheme";
import {
  type LyricsLibrary,
  type ProviderRow,
  lyricsColors,
} from "@/features/monitoring/lyrics-dashboard";
import { formatNumber } from "@/utils/count";

const {
  library,
  providers,
  loading = false,
} = defineProps<{
  library: LyricsLibrary;
  providers: ProviderRow[];
  loading?: boolean;
}>();

const { isDark } = useTheme();

const segments = computed(() => {
  const colors = lyricsColors(isDark.value);

  return [
    { color: colors.found, count: library.found, label: "Found" },
    { color: colors.waiting, count: library.waiting, label: "Waiting" },
    { color: colors.failed, count: library.failed, label: "Failed" },
    { color: colors.noMatch, count: library.noMatch, label: "No match" },
  ];
});

const visibleSegments = computed(() => segments.value.filter((segment) => segment.count > 0));

const total = computed(() => segments.value.reduce((sum, segment) => sum + segment.count, 0));

const barLabel = computed(() =>
  segments.value.map((segment) => `${segment.label}: ${segment.count}`).join(", "),
);
</script>
