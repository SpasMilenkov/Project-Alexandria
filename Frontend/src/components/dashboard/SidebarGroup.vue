<script setup lang="ts">
const { label, collapsible } = defineProps<{
  label: string;
  /** Turns the label into a button that opens and closes the group. */
  collapsible: boolean;
}>();

const open = defineModel<boolean>("open", { default: true });
</script>

<!-- The label of a list of pages in the sidebar, and the list itself. -->
<template>
  <UCollapsible
    v-if="collapsible"
    v-model:open="open"
    class="group/section"
    :ui="{ content: 'overflow-hidden' }"
  >
    <button
      type="button"
      class="flex h-7 w-full cursor-pointer items-center gap-1.5 rounded-md ps-2.5 pe-2 text-left text-[11px] font-semibold tracking-widest text-gray-600 uppercase transition-colors select-none hover:bg-black/4 hover:text-gray-900 focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-primary dark:text-gray-400 dark:hover:bg-white/5 dark:hover:text-gray-100"
    >
      <span class="truncate">{{ label }}</span>
      <!-- A closed group keeps its arrow, the only sign that it hides something. -->
      <UIcon
        name="i-lucide-chevron-down"
        class="ms-auto size-3.5 shrink-0 transition-[opacity,rotate] duration-200 ease-out group-hover/section:opacity-100 group-has-[:focus-visible]/section:opacity-100 pointer-coarse:opacity-100"
        :class="open ? 'opacity-0' : '-rotate-90'"
      />
    </button>

    <template #content>
      <slot />
    </template>
  </UCollapsible>

  <template v-else>
    <p
      class="flex h-7 items-center px-2.5 text-[11px] font-semibold tracking-widest text-gray-600 uppercase select-none dark:text-gray-400"
    >
      {{ label }}
    </p>

    <slot />
  </template>
</template>
