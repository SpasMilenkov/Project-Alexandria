<script setup lang="ts">
import HomeDailyCoverArt from "@/components/dashboard/home/widgets/daily-cover/HomeDailyCoverArt.vue";
import {
  HomeCountdownStyle,
  HomeDailyCoverStyle,
  HomeFocusStyle,
  HomeWidgetType,
} from "@/enums/home-widget";

defineProps<{ type: HomeWidgetType; variant: number }>();
</script>

<template>
  <span
    class="relative flex h-16 w-20 flex-col items-center justify-center gap-1 overflow-hidden rounded-lg border border-gray-200/70 text-gray-900 dark:border-gray-700/70 dark:text-gray-100"
  >
    <template v-if="type === HomeWidgetType.DailyCover">
      <HomeDailyCoverArt day="2026-10-09" :cover-style="variant" class="absolute inset-0" />

      <span
        v-if="variant === HomeDailyCoverStyle.DatePoster"
        class="absolute inset-x-0 bottom-0 bg-default px-1 text-xs"
        ><b>9</b> Fri</span
      >
    </template>

    <template v-else-if="type === HomeWidgetType.Countdown">
      <span
        v-if="variant === HomeCountdownStyle.Ring"
        class="flex size-12 items-center justify-center rounded-full border-4 border-gray-400 text-xl font-bold dark:border-gray-500"
        >12</span
      >
      <span v-else-if="variant === HomeCountdownStyle.Flip" class="flex gap-1">
        <b
          v-for="digit in ['1', '2']"
          :key="digit"
          class="relative rounded bg-accented px-1 text-2xl"
          >{{ digit
          }}<span class="absolute inset-x-0 top-1/2 border-t border-gray-400 dark:border-gray-500"
        /></b>
      </span>
      <template v-else>
        <b class="text-2xl">12<span class="ml-1 text-xs font-normal">days</span></b>
        <span v-if="variant === HomeCountdownStyle.DayDots" class="grid grid-cols-10 gap-0.5">
          <span
            v-for="dot in 30"
            :key="dot"
            class="size-1 rounded-full"
            :class="dot < 19 ? 'bg-gray-500 dark:bg-gray-400' : 'bg-accented'"
          />
        </span>
      </template>
    </template>

    <template v-else>
      <svg
        v-if="variant === HomeFocusStyle.Ring"
        viewBox="0 0 48 48"
        class="size-14"
        aria-hidden="true"
      >
        <g class="stroke-gray-500 dark:stroke-gray-400" stroke-width="1.5">
          <path
            v-for="tick in 12"
            :key="tick"
            d="M24 1V4"
            :transform="`rotate(${tick * 30} 24 24)`"
          />
        </g>
        <circle cx="24" cy="24" r="17" class="fill-primary/25" />
        <path d="M24 24V7A17 17 0 1 1 7 24Z" class="fill-primary" />
        <circle cx="24" cy="24" r="7" class="fill-white dark:fill-neutral-900" />
      </svg>
      <span
        v-else-if="variant === HomeFocusStyle.Digital"
        class="absolute inset-0 flex items-center justify-center"
      >
        <span class="absolute inset-x-0 bottom-0 h-3/5 bg-primary/30" />
        <b class="relative text-2xl">25</b>
      </span>
      <template v-else>
        <b class="text-sm">25:00</b>
        <span class="flex h-6 w-16 items-end gap-0.5">
          <span
            v-for="block in 6"
            :key="block"
            class="rounded-sm"
            :class="block % 2 ? 'h-full bg-primary' : 'h-1/2 bg-gray-500 dark:bg-gray-400'"
            :style="{ flex: block % 2 ? 4 : 1 }"
          />
        </span>
      </template>
    </template>
  </span>
</template>
