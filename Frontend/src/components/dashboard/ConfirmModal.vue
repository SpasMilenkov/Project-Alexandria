<template>
  <UModal
    :open="open"
    :title="title"
    :description="description"
    :close="{ onClick: () => emit('close', false) }"
    :ui="{ content: glassModalContent }"
  >
    <template #body>
      <div class="space-y-4 p-1">
        <UAlert
          v-if="alert"
          :color="alert.color ?? (dangerMode ? 'error' : 'warning')"
          variant="subtle"
          :icon="alert.icon ?? 'i-lucide-triangle-alert'"
          :title="alert.title"
          :description="alert.description"
        />
        <slot />
      </div>
    </template>

    <template #footer>
      <div class="flex w-full justify-end gap-2">
        <UButton
          :label="cancelLabel"
          color="neutral"
          variant="outline"
          @click="emit('close', false)"
        />
        <UButton
          :label="confirmLabel"
          :color="dangerMode ? 'error' : confirmColor"
          variant="solid"
          :icon="confirmIcon"
          :loading="loading"
          @click="emit('close', true)"
        />
      </div>
    </template>
  </UModal>
</template>

<script setup lang="ts">
import { useModalBackGuard } from "@/composables/useModalBackGuard";
import { glassModalContent } from "@/utils/modal-ui";

interface AlertProps {
  title: string;
  description?: string;
  color?: "error" | "success" | "primary" | "secondary" | "info" | "warning" | "neutral";
  icon?: string;
}

interface Props {
  open?: boolean;
  title?: string;
  description?: string;
  confirmLabel?: string;
  cancelLabel?: string;
  confirmIcon?: string;
  confirmColor?: "error" | "success" | "primary" | "secondary" | "info" | "warning" | "neutral";
  dangerMode?: boolean;
  loading?: boolean;
  alert?: AlertProps;
}

const {
  cancelLabel = "Cancel",
  confirmColor = "primary",
  confirmIcon = "i-lucide-check",
  confirmLabel = "Confirm",
  dangerMode = false,
  loading = false,
  open = false,
  title = "Confirm",
} = defineProps<Props>();

// Pages keep this modal mounted while it is closed, so the guard follows `open`.
useModalBackGuard(
  () => emit("close", false),
  () => open,
);

// 'confirm' = the action button was clicked (submit the inner form or proceed)
// 'close'   = modal should close (cancel, backdrop, X button)
const emit = defineEmits<{
  confirm: [];
  close: [confirmed: boolean];
}>();
</script>
