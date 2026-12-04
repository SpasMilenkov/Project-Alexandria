<script setup lang="ts">
import { ref, useTemplateRef } from "vue";

import type { NoteUploadToChoice } from "@/features/notes/note-uploads";

import DirectoryPicker from "@/components/common/DirectoryPicker.vue";
import { useModalBackGuard } from "@/composables/useModalBackGuard";
import { glassModalContent } from "@/utils/modal-ui";

// Starts at the notes uploads folder; the choice lasts for this one upload.
const {
  open = false,
  initialId = "",
  initialName = "",
} = defineProps<{
  open?: boolean;
  initialId?: string;
  initialName?: string;
}>();

const emit = defineEmits<{ close: [choice: NoteUploadToChoice | false] }>();

const folderId = ref<string | undefined>(initialId || undefined);
const destinationName = ref(initialName);
const fileInput = useTemplateRef<HTMLInputElement>("fileInput");

useModalBackGuard(
  () => emit("close", false),
  () => open,
);

// The files are picked from inside the modal, so the browser sees the click that opens its file
// dialog as the user's own.
const chooseFiles = () => {
  fileInput.value?.click();
};

const onFilesChosen = (event: Event) => {
  const input = event.target as HTMLInputElement;
  const files = [...(input.files ?? [])];

  input.value = "";

  if (files.length > 0) emit("close", { files, folderId: folderId.value ?? null });
};
</script>

<template>
  <UModal
    :open="open"
    title="Upload to a folder"
    description="The files are embedded in the note and saved in the folder you pick."
    :close="{ onClick: () => emit('close', false) }"
    :ui="{ content: glassModalContent }"
  >
    <template #body>
      <div class="space-y-4 p-1">
        <DirectoryPicker
          v-model="folderId"
          v-model:destination-name="destinationName"
          :initial-id="initialId"
          :initial-name="initialName"
        />

        <input ref="fileInput" type="file" multiple class="hidden" @change="onFilesChosen" />
      </div>
    </template>

    <template #footer>
      <div class="flex w-full justify-end gap-2">
        <UButton label="Cancel" color="neutral" variant="outline" @click="emit('close', false)" />
        <UButton
          :label="`Choose files for ${destinationName}`"
          icon="i-lucide-upload"
          color="primary"
          variant="solid"
          class="min-w-0"
          :ui="{ label: 'truncate' }"
          @click="chooseFiles"
        />
      </div>
    </template>
  </UModal>
</template>
