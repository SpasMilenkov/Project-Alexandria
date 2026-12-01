<template>
  <div class="flex flex-1 items-center justify-center">
    <div class="w-full max-w-4xl">
      <div
        class="overflow-hidden rounded-2xl border border-gray-200/60 bg-white shadow-lg shadow-black/5 dark:border-gray-700/50 dark:bg-neutral-900"
      >
        <div class="flex flex-col lg:flex-row lg:min-h-120">
          <!-- LEFT: form pane -->
          <div
            class="flex flex-col justify-between p-4 md:p-8 lg:w-[52%] lg:border-r lg:border-gray-200/60 lg:dark:border-gray-700/50"
          >
            <!-- Header -->
            <div>
              <div class="mb-7 flex items-start gap-4">
                <div
                  class="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl bg-primary/10"
                >
                  <UIcon name="i-lucide-rotate-ccw-key" class="h-5 w-5 text-primary" />
                </div>
                <div>
                  <h1 class="text-xl font-semibold tracking-tight text-gray-900 dark:text-gray-100">
                    Create your password
                  </h1>
                  <p class="mt-1 text-sm leading-relaxed text-gray-500 dark:text-gray-400">
                    Your administrator set a temporary password for this account. Replace it with
                    something only you know.
                  </p>
                </div>
              </div>

              <UForm
                :schema="changePasswordSchema"
                :state="form"
                class="space-y-5"
                @submit="handleSubmit"
                @keydown.enter="handleSubmit"
              >
                <!-- Temporary password -->
                <UFormField
                  label="Temporary password"
                  name="initialPassword"
                  description="The one-time password you received from your administrator."
                >
                  <UInput
                    v-model="form.initialPassword"
                    :type="show.initial ? 'text' : 'password'"
                    placeholder="Paste the temporary password"
                    autocomplete="current-password"
                    class="w-full"
                    :ui="{ base: 'w-full' }"
                  >
                    <template #trailing>
                      <button
                        type="button"
                        class="flex items-center text-gray-400 transition-colors hover:text-gray-600 dark:hover:text-gray-300"
                        :aria-label="show.initial ? 'Hide password' : 'Show password'"
                        @click="show.initial = !show.initial"
                      >
                        <UIcon
                          :name="show.initial ? 'i-lucide-eye-off' : 'i-lucide-eye'"
                          class="h-4 w-4"
                        />
                      </button>
                    </template>
                  </UInput>
                </UFormField>

                <!-- New password -->
                <UFormField label="New password" name="newPassword">
                  <UInput
                    v-model="form.newPassword"
                    :type="show.new ? 'text' : 'password'"
                    placeholder="Create a strong password"
                    autocomplete="new-password"
                    class="w-full"
                    :ui="{ base: 'w-full' }"
                  >
                    <template #trailing>
                      <button
                        type="button"
                        class="flex items-center text-gray-400 transition-colors hover:text-gray-600 dark:hover:text-gray-300"
                        :aria-label="show.new ? 'Hide password' : 'Show password'"
                        @click="show.new = !show.new"
                      >
                        <UIcon
                          :name="show.new ? 'i-lucide-eye-off' : 'i-lucide-eye'"
                          class="h-4 w-4"
                        />
                      </button>
                    </template>
                  </UInput>
                </UFormField>

                <!-- Confirm password -->
                <UFormField label="Confirm new password" name="confirmPassword">
                  <UInput
                    v-model="form.confirmPassword"
                    :type="show.confirm ? 'text' : 'password'"
                    placeholder="Repeat your new password"
                    autocomplete="new-password"
                    class="w-full"
                    :ui="{ base: 'w-full' }"
                  >
                    <template #trailing>
                      <button
                        type="button"
                        class="flex items-center text-gray-400 transition-colors hover:text-gray-600 dark:hover:text-gray-300"
                        :aria-label="show.confirm ? 'Hide password' : 'Show password'"
                        @click="show.confirm = !show.confirm"
                      >
                        <UIcon
                          :name="show.confirm ? 'i-lucide-eye-off' : 'i-lucide-eye'"
                          class="h-4 w-4"
                        />
                      </button>
                    </template>
                  </UInput>
                </UFormField>

                <!-- Server error -->
                <Transition
                  enter-active-class="transition-all duration-200 ease-out"
                  enter-from-class="opacity-0 -translate-y-1"
                  leave-active-class="transition-all duration-150 ease-in"
                  leave-to-class="opacity-0"
                >
                  <div
                    v-if="serverError"
                    class="flex items-start gap-3 rounded-xl border border-red-200/70 bg-red-50/70 px-4 py-3.5 dark:border-red-900/50 dark:bg-red-950/30"
                  >
                    <UIcon
                      name="i-lucide-circle-alert"
                      class="mt-0.5 h-4 w-4 shrink-0 text-red-500"
                    />
                    <div>
                      <p class="text-sm font-medium text-red-700 dark:text-red-400">
                        {{ serverError.title }}
                      </p>
                      <p
                        v-if="serverError.hint"
                        class="mt-0.5 text-xs text-red-600 dark:text-red-400"
                      >
                        {{ serverError.hint }}
                      </p>
                    </div>
                  </div>
                </Transition>

                <UButton
                  type="submit"
                  color="primary"
                  variant="solid"
                  size="lg"
                  block
                  trailing-icon="i-lucide-arrow-right"
                >
                  Set password & continue
                </UButton>
              </UForm>
            </div>
          </div>

          <!-- RIGHT: strength & requirements pane -->
          <div
            class="flex flex-col justify-center gap-8 bg-neutral-50 p-8 dark:bg-neutral-800 lg:flex-1"
          >
            <!-- Strength meter -->
            <div>
              <p
                class="mb-3 text-xs font-semibold uppercase tracking-widest text-gray-400 dark:text-gray-300"
              >
                Password strength
              </p>
              <PasswordStrengthMeter
                :password="form.newPassword"
                :user-inputs="strengthInputs"
                size="md"
                idle-label="Enter a password to see its strength"
              />
            </div>

            <!-- Divider -->
            <div class="border-t border-gray-200/60 dark:border-gray-700/50" />

            <!-- Requirements -->
            <div>
              <p
                class="mb-4 text-xs font-semibold uppercase tracking-widest text-gray-400 dark:text-gray-400"
              >
                Requirements
              </p>
              <PasswordRequirementList :requirements="requirements" size="md" />
            </div>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed, reactive, watch } from "vue";
import { useRoute, useRouter } from "vue-router";

import type { ApiError } from "@/api/errors";

import PasswordRequirementList from "@/components/common/PasswordRequirementList.vue";
import PasswordStrengthMeter from "@/components/common/PasswordStrengthMeter.vue";
import { useOnboardingGuard } from "@/composables/useOnboardingGuard";
import { OnboardingStep } from "@/enums";
import {
  ACCOUNT_PASSWORD_MIN_LENGTH,
  getPasswordRequirements,
  personalPasswordWords,
} from "@/features/password/strength";
import { changeInitialPassword } from "@/mutations/user";
import { changePasswordSchema } from "@/schemas/user";
import { useAuthStore } from "@/stores/auth";

useOnboardingGuard(OnboardingStep.SetPassword);

const authStore = useAuthStore();
const router = useRouter();
const route = useRoute();
const { mutate, error: mutationError, status } = changeInitialPassword();

watch(status, (s) => {
  if (s === "success") router.replace({ name: "setup-profile", query: route.query });
});

const form = reactive({ confirmPassword: "", initialPassword: "", newPassword: "" });
const show = reactive({ confirm: false, initial: false, new: false });

interface ServerErrorBody {
  errors?: Record<string, string[]>;
  message?: string;
}

const firstFieldError = (body: ServerErrorBody | undefined, field: string) =>
  body?.errors?.[field]?.[0];

const serverError = computed(() => {
  if (!mutationError.value) return null;
  const apiErr = mutationError.value as ApiError<ServerErrorBody>;
  const httpStatus = apiErr?.status;
  const serverMessage = apiErr?.data?.message;

  // A 400 can be about either password, so the field the server named decides the wording.
  const newPasswordError = firstFieldError(apiErr?.data, "newPassword");
  if (httpStatus === 400 && newPasswordError) {
    return {
      hint: "Update the new password, then try again.",
      title: newPasswordError,
    };
  }

  const map: Record<number, { title: string; hint?: string }> = {
    400: {
      hint: "Double-check the password your administrator sent you, then try again.",
      title: "The temporary password you entered is incorrect.",
    },
    401: {
      hint: "Please log out and log back in, then try again.",
      title: "Your session has expired.",
    },
    403: {
      hint: "Contact your administrator if you think this is a mistake.",
      title: "This action isn't allowed for your account.",
    },
    404: {
      hint: "If your account was just created, try logging in again from the start.",
      title: "Account not found.",
    },
    409: {
      hint: "Reload the page to continue setting up your account.",
      title: "Your password is already set.",
    },
    422: {
      hint: "Make sure all five requirements are satisfied.",
      title: "Your new password doesn't meet the requirements.",
    },
    429: { hint: "Wait a minute before trying again.", title: "Too many attempts." },
  };

  if (httpStatus && map[httpStatus]) return map[httpStatus];
  if (httpStatus && httpStatus >= 500)
    return {
      hint: "This is not your fault — please try again in a moment.",
      title: "Something went wrong on our end.",
    };
  return {
    hint: "If this keeps happening, please contact your administrator.",
    title:
      serverMessage && serverMessage.length < 120 ? serverMessage : "An unexpected error occurred.",
  };
});

const requirements = computed(() =>
  getPasswordRequirements(form.newPassword, ACCOUNT_PASSWORD_MIN_LENGTH),
);

// The temporary password counts too: a small change to it is as guessable as keeping it.
const strengthInputs = computed(() => [
  ...personalPasswordWords(authStore.user?.user.name, authStore.user?.user.email),
  form.initialPassword,
]);

const handleSubmit = () => {
  mutate({ ...form });
};
</script>
