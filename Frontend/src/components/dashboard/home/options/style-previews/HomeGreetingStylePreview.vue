<script setup lang="ts">
import HomeLandscapeArt from "@/components/dashboard/home/widgets/greeting/HomeLandscapeArt.vue";
import { useMinuteNow } from "@/composables/useMinuteNow";
import { HomeGreetingScene, HomeGreetingStyle } from "@/enums/home-widget";

const { greetingStyle, scene = HomeGreetingScene.Mountains } = defineProps<{
  greetingStyle: HomeGreetingStyle;
  scene?: HomeGreetingScene;
}>();

const now = useMinuteNow();
</script>

<template>
  <span
    v-if="greetingStyle === HomeGreetingStyle.Landscape"
    class="block h-24 w-32 shrink-0 overflow-hidden rounded-lg"
    aria-hidden="true"
  >
    <HomeLandscapeArt :scene="scene" :timestamp="now.getTime()" :aspect="4 / 3" />
  </span>

  <span
    v-else
    class="flex h-24 w-32 shrink-0 gap-2 overflow-hidden rounded-lg bg-elevated p-3 text-gray-900 dark:text-gray-100"
    :class="
      greetingStyle === HomeGreetingStyle.Welcome
        ? 'flex-row-reverse items-center justify-between'
        : 'items-center'
    "
    aria-hidden="true"
  >
    <span
      class="shrink-0 leading-none"
      :class="greetingStyle === HomeGreetingStyle.Welcome ? 'text-3xl' : 'text-xl'"
      >👋</span
    >

    <span
      v-if="greetingStyle === HomeGreetingStyle.Welcome"
      class="flex min-w-0 flex-col leading-none"
    >
      <span class="text-xs">Good day,</span>
      <span class="text-2xl font-extrabold tracking-tight">Alex</span>
    </span>

    <span v-else class="min-w-0 text-sm leading-tight"
      >Good day, <span class="font-bold">Alex</span></span
    >
  </span>
</template>
