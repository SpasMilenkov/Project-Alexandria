<template>
  <UModal
    :open="open"
    :title="user?.isLockedOut ? 'Remove Restriction' : 'Restrict Account'"
    :description="description"
    :close="{ onClick: () => emit('close', false) }"
    :ui="{ content: glassModalContent }"
  >
    <template #body>
      <div class="space-y-4 p-1">
        <UAlert
          :color="user?.isLockedOut ? 'success' : 'warning'"
          variant="subtle"
          :icon="user?.isLockedOut ? 'i-lucide-lock-open' : 'i-lucide-triangle-alert'"
          :title="
            user?.isLockedOut
              ? 'The user will regain access immediately.'
              : 'The user will be unable to sign in until this date.'
          "
        />

        <UForm
          v-if="!user?.isLockedOut"
          ref="form"
          :schema="restrictUserSchema"
          :state="state"
          class="space-y-4"
          @submit="onSubmit"
        >
          <UFormField
            label="Lockout ends on"
            name="lockoutEndDate"
            description="Must be a future date."
            class="w-full"
          >
            <!-- @vue-ignore -->
            <UInputDate ref="lockoutEndDateInput" v-model="state.lockoutEndDate" class="w-full">
              <template #trailing>
                <UPopover :reference="lockoutEndDateInput?.inputsRef[3]?.$el">
                  <UButton
                    color="neutral"
                    variant="link"
                    size="sm"
                    icon="i-lucide-calendar"
                    aria-label="Pick a date"
                    class="px-0"
                  />
                  <template #content>
                    <!-- @vue-ignore -->
                    <UCalendar v-model="state.lockoutEndDate" :week-starts-on="1" />
                  </template>
                </UPopover>
              </template>
            </UInputDate>
          </UFormField>
        </UForm>
      </div>
    </template>

    <template #footer>
      <div class="flex w-full justify-end gap-2">
        <UButton label="Cancel" color="neutral" variant="outline" @click="emit('close', false)" />
        <UButton
          :label="user?.isLockedOut ? 'Remove restriction' : 'Apply restriction'"
          :icon="user?.isLockedOut ? 'i-lucide-lock-open' : 'i-lucide-lock'"
          color="warning"
          variant="solid"
          :loading="loading"
          @click="handleConfirm"
        />
      </div>
    </template>
  </UModal>
</template>

<script setup lang="ts">
import type { CalendarDate } from "@internationalized/date";
import type { FormSubmitEvent } from "@nuxt/ui";

import { computed, reactive, useTemplateRef, watch } from "vue";

import type { UserDetailsDto } from "@/types/user";

import { useModalBackGuard } from "@/composables/useModalBackGuard";
import { type RestrictUserSchema, restrictUserSchema } from "@/schemas/user";
import { glassModalContent } from "@/utils/modal-ui";

const { user } = defineProps<{
  open: boolean;
  user: UserDetailsDto | null;
  loading?: boolean;
}>();

const emit = defineEmits<{
  submit: [data: RestrictUserSchema | { userId: string }];
  close: [confirmed: boolean];
}>();

useModalBackGuard(() => emit("close", false));

const form = useTemplateRef("form");
const lockoutEndDateInput = useTemplateRef("lockoutEndDateInput");

const state = reactive<{ lockoutEndDate: CalendarDate | undefined; userId: string }>({
  lockoutEndDate: undefined,
  userId: "",
});

watch(
  () => user,
  (nextUser) => {
    state.userId = nextUser?.id ?? "";
    state.lockoutEndDate = undefined;
  },
  { immediate: true },
);

const description = computed(() => {
  if (!user) return "";

  const outcome = user.isLockedOut ? "unlocked immediately" : "locked until the chosen date";

  return `@${user.userName} will be ${outcome}`;
});

const handleConfirm = () => {
  if (user?.isLockedOut) {
    emit("submit", { userId: user.id });
  } else {
    form.value?.submit();
  }
};

const onSubmit = (event: FormSubmitEvent<RestrictUserSchema>) => {
  emit("submit", event.data);
};
</script>
