<template>
  <div class="flex min-w-0 flex-col gap-3 p-3 text-left">
    <div class="flex items-start gap-2.5">
      <span
        class="flex size-8 shrink-0 items-center justify-center rounded-lg bg-gray-500/15 text-gray-900 dark:text-gray-100"
      >
        <UIcon :name="icon" class="size-4" aria-hidden="true" />
      </span>

      <!-- wrap-anywhere, unlike break-word, also shrinks the min-content width, so a
           long unbroken name (a hash, a URL) wraps instead of widening the card. -->
      <div class="min-w-0 flex-1">
        <p
          class="line-clamp-2 wrap-anywhere text-sm leading-snug font-semibold text-gray-900 dark:text-gray-100"
        >
          {{ name }}
        </p>

        <p class="truncate text-xs text-gray-600 dark:text-gray-400">{{ subtitle }}</p>
      </div>
    </div>

    <!-- Content that matters more than the stats, such as where a search matched. -->
    <slot name="lead" />

    <dl
      class="grid grid-cols-2 gap-x-4 gap-y-2 border-t border-gray-200/70 pt-3 dark:border-gray-700/70"
    >
      <slot />
    </dl>

    <div v-if="$slots.notes" class="flex flex-col gap-1">
      <slot name="notes" />
    </div>

    <slot name="footer" />
  </div>
</template>

<script setup lang="ts">
// Shared shell for the explorer's rich tooltips: icon and name, a compact grid of
// ExplorerTooltipStat pairs under a hairline, and optional ExplorerTooltipNote lines.
const { icon, name, subtitle } = defineProps<{
  icon: string;
  name: string;
  subtitle: string;
}>();
</script>
