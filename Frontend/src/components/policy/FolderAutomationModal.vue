<script setup lang="ts">
import { useModalBackGuard } from "@/composables/useModalBackGuard";
import { glassModalContent } from "@/utils/modal-ui";

import PolicySection from "./PolicySection.vue";

const { directoryId, directoryName } = defineProps<{
  directoryId: string;
  directoryName: string;
}>();

const emit = defineEmits<{ close: [] }>();

useModalBackGuard(() => emit("close"));

const modalUi = {
  content: glassModalContent,
  title: "truncate",
  wrapper: "min-w-0 pe-8",
};
</script>

<template>
  <UModal :title="directoryName" :close="{ onClick: () => emit('close') }" :ui="modalUi">
    <template #body>
      <PolicySection :directory-id="directoryId" />
    </template>
  </UModal>
</template>
