<script setup lang="ts">
import { computed } from "vue";

const { volume } = defineProps<{ volume: number }>();

const percent = computed(() => Math.round(volume * 100));
</script>

<template>
  <!-- The slider already reads the level out to screen readers. -->
  <span
    class="inline-flex items-baseline justify-center gap-px font-bold leading-none tabular-nums"
    aria-hidden="true"
  >
    {{ percent }}<span class="text-[0.6em] font-semibold">%</span>
  </span>
</template>
