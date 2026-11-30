<template>
  <p class="flex items-start gap-1.5 text-xs text-gray-600 dark:text-gray-400">
    <UIcon :name="icon" class="mt-px size-3.5 shrink-0" aria-hidden="true" />
    <span><slot /></span>
  </p>
</template>

<script setup lang="ts">
const { icon } = defineProps<{
  icon: string;
}>();
</script>
