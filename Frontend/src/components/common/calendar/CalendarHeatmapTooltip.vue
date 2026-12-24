<script setup lang="ts">
import { reactive } from "vue";

// Holds the pointer position itself, so moving over the heatmap never re-renders its cells.
const state = reactive({ text: "", visible: false, x: 0, y: 0 });

const move = (event: MouseEvent) => {
  state.x = event.clientX;
  state.y = event.clientY;
};

const show = (event: MouseEvent, text: string) => {
  state.text = text;
  state.visible = true;
  move(event);
};

const hide = () => {
  state.visible = false;
};

defineExpose({ hide, move, show });
</script>

<template>
  <Teleport to="body">
    <Transition
      enter-active-class="transition-opacity duration-100"
      enter-from-class="opacity-0"
      enter-to-class="opacity-100"
      leave-active-class="transition-opacity duration-75"
      leave-from-class="opacity-100"
      leave-to-class="opacity-0"
    >
      <div
        v-if="state.visible"
        class="pointer-events-none fixed z-50 rounded-md bg-gray-900 px-2 py-1 text-xs font-medium whitespace-nowrap text-white shadow-md dark:bg-gray-100 dark:text-gray-900"
        :style="{ left: `${state.x + 12}px`, top: `${state.y - 32}px` }"
      >
        {{ state.text }}
      </div>
    </Transition>
  </Teleport>
</template>
