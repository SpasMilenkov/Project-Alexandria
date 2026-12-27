<script setup lang="ts">
import { computed, ref } from "vue";

import type { TranspilationJobResponse } from "@/api/streaming";

import { AudioRung, VideoRung } from "@/api/policy";
import BlockSpinner from "@/components/common/BlockSpinner.vue";
import { JobStatus } from "@/enums/job-status";
import { CONVERSION_COLUMNS, conversionSeconds, failureReason } from "@/features/media/conversions";
import { formatCount } from "@/utils/count";
import { formatDateTime, formatDuration, formatTimeAgo } from "@/utils/date-formatters";

const { job, busy = false } = defineProps<{
  job: TranspilationJobResponse;
  busy?: boolean;
}>();

const emit = defineEmits<{
  cancel: [];
  /** Without qualities the job keeps the ones it had. */
  convert: [qualities?: number[]];
  copyError: [text: string];
}>();

interface StatusLook {
  label: string;
  icon: string;
  iconClass: string;
  textClass: string;
}

const MUTED_TEXT = "text-gray-600 dark:text-gray-400";
const MUTED_ICON = "text-gray-500 dark:text-gray-500";

const STATUS_LOOKS: Record<JobStatus, StatusLook> = {
  [JobStatus.Queued]: {
    label: "Waiting",
    icon: "i-lucide-clock",
    iconClass: MUTED_ICON,
    textClass: MUTED_TEXT,
  },
  [JobStatus.Processing]: {
    label: "Converting",
    icon: "i-lucide-loader-circle",
    iconClass: "text-blue-700 dark:text-blue-400",
    textClass: "font-medium text-blue-700 dark:text-blue-400",
  },
  [JobStatus.CancellationRequested]: {
    label: "Cancelling",
    icon: "i-lucide-loader-circle",
    iconClass: MUTED_ICON,
    textClass: MUTED_TEXT,
  },
  [JobStatus.Partial]: {
    label: "Partly ready",
    icon: "i-lucide-clock-alert",
    iconClass: "text-amber-700 dark:text-amber-400",
    textClass: "text-amber-700 dark:text-amber-400",
  },
  [JobStatus.Ready]: {
    label: "Ready",
    icon: "i-lucide-circle-check",
    iconClass: "text-emerald-600 dark:text-emerald-400",
    textClass: MUTED_TEXT,
  },
  [JobStatus.Failed]: {
    label: "Failed",
    icon: "i-lucide-circle-alert",
    iconClass: "text-red-600 dark:text-red-400",
    textClass: "font-medium text-red-600 dark:text-red-400",
  },
  [JobStatus.Cancelled]: {
    label: "Cancelled",
    icon: "i-lucide-circle-x",
    iconClass: MUTED_ICON,
    textClass: MUTED_TEXT,
  },
};

const AUDIO_QUALITIES = [
  { label: "96", value: AudioRung.Kbps96 },
  { label: "128", value: AudioRung.Kbps128 },
  { label: "192", value: AudioRung.Kbps192 },
  { label: "256", value: AudioRung.Kbps256 },
  { label: "320", value: AudioRung.Kbps320 },
];

const VIDEO_QUALITIES = [
  { label: "360p", value: VideoRung.P360 },
  { label: "480p", value: VideoRung.P480 },
  { label: "720p", value: VideoRung.P720 },
  { label: "1080p", value: VideoRung.P1080 },
  { label: "1440p", value: VideoRung.P1440 },
  { label: "2160p", value: VideoRung.P2160 },
];

const look = computed(() => STATUS_LOOKS[job.status]);
const isConverting = computed(() => job.status === JobStatus.Processing);
const isFailed = computed(() => job.status === JobStatus.Failed);
const isSpinning = computed(
  () => isConverting.value || job.status === JobStatus.CancellationRequested,
);

const canCancel = computed(() => isConverting.value || job.status === JobStatus.Queued);
const canConvert = computed(() => !canCancel.value && !isSpinning.value);

const statusText = computed(() => {
  const reason = isFailed.value ? failureReason(job.errorDetail) : undefined;

  return reason ? `${look.value.label}, ${reason}` : look.value.label;
});

const qualityOptions = computed<{ label: string; value: number }[]>(() =>
  job.isVideo ? VIDEO_QUALITIES : AUDIO_QUALITIES,
);
const currentQualities = computed<number[]>(
  () => (job.isVideo ? job.videoRungs : job.audioRungs) ?? [],
);

const qualitiesText = computed(() => {
  const labels = qualityOptions.value
    .filter((option) => currentQualities.value.includes(option.value))
    .map((option) => option.label)
    .join(", ");

  return labels && !job.isVideo ? `${labels} kbps` : labels;
});

const took = computed(() => {
  const seconds = conversionSeconds(job);

  return seconds === undefined ? "" : formatDuration(seconds);
});

const added = computed(() =>
  formatTimeAgo(job.createdAt, { absoluteAfterDays: 7, style: "narrow" }),
);

const errorOpen = ref(false);

const pickerOpen = ref(false);
const picked = ref<number[]>([]);

const pickerLabel = computed(() => (isFailed.value ? "Choose qualities" : "Convert again"));
const pickerIcon = computed(() =>
  isFailed.value ? "i-lucide-sliders-horizontal" : "i-lucide-refresh-cw",
);

const startPicking = () => {
  picked.value = [...currentQualities.value];
};

const toggleQuality = (value: number) => {
  picked.value = picked.value.includes(value)
    ? picked.value.filter((item) => item !== value)
    : [...picked.value, value];
};

const convertPicked = () => {
  pickerOpen.value = false;
  emit("convert", picked.value);
};
</script>

<template>
  <li
    class="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 gap-y-1 px-4 py-3 text-sm transition-colors @5xl:gap-x-6 hover:bg-black/[0.02] dark:hover:bg-white/[0.03]"
    :class="CONVERSION_COLUMNS"
  >
    <div class="order-1 flex min-h-7 min-w-0 items-center gap-2 @5xl:order-none">
      <UIcon
        :name="job.isVideo ? 'i-lucide-video' : 'i-lucide-music'"
        class="size-4 shrink-0 text-gray-500 dark:text-gray-500"
      />
      <span
        class="truncate font-medium text-gray-900 dark:text-gray-100"
        :title="job.fileName ?? job.versionId"
      >
        {{ job.fileName ?? job.versionId }}
      </span>
      <span
        v-if="(job.versionNumber ?? 1) > 1"
        class="shrink-0 text-xs text-gray-600 dark:text-gray-400"
        :title="`Version ${job.versionNumber}`"
      >
        v{{ job.versionNumber }}
      </span>
    </div>

    <span
      class="hidden truncate tabular-nums text-gray-600 @5xl:block dark:text-gray-400"
      :title="qualitiesText"
    >
      {{ qualitiesText }}
    </span>

    <div class="order-3 flex min-w-0 items-center gap-2 @5xl:order-none">
      <BlockSpinner
        v-if="isSpinning"
        :size="14"
        aria-hidden="true"
        class="shrink-0"
        :class="look.iconClass"
      />
      <UIcon v-else :name="look.icon" class="size-4 shrink-0" :class="look.iconClass" />

      <span class="truncate" :class="look.textClass" :title="statusText">{{ statusText }}</span>

      <template v-if="isConverting">
        <span
          class="h-1.5 min-w-12 max-w-36 flex-1 overflow-hidden rounded-full bg-black/10 dark:bg-white/10"
          aria-hidden="true"
        >
          <span
            class="block h-full rounded-full bg-blue-500 transition-all duration-500"
            :style="{ width: `${job.progressPercent}%` }"
          />
        </span>
        <span class="shrink-0 text-xs tabular-nums text-gray-600 dark:text-gray-400">
          {{ job.progressPercent }}%
        </span>
      </template>

      <span
        v-if="job.retryCount > 0"
        class="inline-flex shrink-0 items-center gap-1 text-xs tabular-nums text-amber-700 dark:text-amber-400"
        :title="formatCount(job.retryCount, 'retry', 'retries')"
      >
        <UIcon name="i-lucide-rotate-ccw" class="size-3.5" />
        {{ job.retryCount }}
      </span>

      <button
        v-if="job.errorDetail"
        type="button"
        class="shrink-0 text-xs text-gray-600 underline underline-offset-2 transition-colors hover:text-gray-900 dark:text-gray-400 dark:hover:text-gray-100"
        :aria-expanded="errorOpen"
        @click="errorOpen = !errorOpen"
      >
        {{ errorOpen ? "Hide details" : "Details" }}
      </button>
    </div>

    <span class="hidden tabular-nums text-gray-600 @5xl:block dark:text-gray-400">{{ took }}</span>

    <span
      class="order-4 whitespace-nowrap text-right text-xs tabular-nums text-gray-600 @5xl:order-none @5xl:text-left @5xl:text-sm dark:text-gray-400"
      :title="formatDateTime(job.createdAt)"
    >
      {{ added }}
    </span>

    <div class="order-2 flex items-center justify-end gap-1 @5xl:order-none">
      <UButton
        v-if="canCancel"
        color="neutral"
        variant="ghost"
        size="sm"
        :loading="busy"
        @click="emit('cancel')"
      >
        Cancel
      </UButton>

      <UButton
        v-if="isFailed"
        color="neutral"
        variant="outline"
        size="sm"
        class="whitespace-nowrap"
        :loading="busy"
        @click="emit('convert')"
      >
        Try again
      </UButton>

      <UPopover v-if="canConvert" v-model:open="pickerOpen">
        <UButton
          :icon="pickerIcon"
          color="neutral"
          variant="ghost"
          size="sm"
          square
          class="justify-center"
          :aria-label="pickerLabel"
          :title="pickerLabel"
          :disabled="busy"
          @click="startPicking"
        />

        <template #content>
          <div class="w-60 space-y-3 p-4 frosted-glass glass-surface-strong">
            <p class="m-0 text-xs font-semibold text-gray-900 dark:text-gray-100">
              {{ job.isVideo ? "Qualities" : "Qualities in kbps" }}
            </p>
            <div class="flex flex-wrap gap-2">
              <button
                v-for="option in qualityOptions"
                :key="option.value"
                type="button"
                class="rounded-md border px-2 py-0.5 text-xs transition-all"
                :class="
                  picked.includes(option.value)
                    ? 'border-primary/60 bg-primary/10 text-primary ring-1 ring-primary scale-[1.03]'
                    : 'border-gray-200/70 text-gray-600 hover:border-gray-300 dark:border-gray-700/70 dark:text-gray-400 dark:hover:border-gray-600'
                "
                :aria-pressed="picked.includes(option.value)"
                @click="toggleQuality(option.value)"
              >
                {{ option.label }}
              </button>
            </div>
            <div class="flex justify-end border-t border-gray-200/70 pt-3 dark:border-gray-700/70">
              <UButton
                color="primary"
                variant="solid"
                size="xs"
                :disabled="picked.length === 0"
                @click="convertPicked"
              >
                Convert
              </UButton>
            </div>
          </div>
        </template>
      </UPopover>
    </div>

    <div
      v-if="job.errorDetail && errorOpen"
      data-error-detail
      class="order-5 col-span-full mb-1.5 overflow-hidden rounded-lg border border-red-200/60 bg-red-50/80 @5xl:order-none dark:border-red-500/20 dark:bg-red-500/[0.07]"
    >
      <div
        class="flex items-center justify-between border-b border-red-200/40 py-1 pl-3 pr-2 dark:border-red-500/15"
      >
        <span class="text-xs font-medium text-red-600 dark:text-red-400">Error detail</span>
        <UButton
          icon="i-lucide-copy"
          color="error"
          variant="ghost"
          size="xs"
          @click="emit('copyError', job.errorDetail)"
        >
          Copy
        </UButton>
      </div>
      <pre
        class="m-0 max-h-64 overflow-y-auto whitespace-pre-wrap px-3 py-2 font-mono text-xs leading-relaxed text-red-700 wrap-anywhere dark:text-red-300"
        >{{ job.errorDetail }}</pre>
    </div>
  </li>
</template>
