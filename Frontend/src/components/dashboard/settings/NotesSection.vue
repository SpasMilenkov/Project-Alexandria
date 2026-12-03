<script setup lang="ts">
import { computed } from "vue";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import { useAppToast } from "@/composables/useAppToast";
import { useNotesUploadsFolder } from "@/composables/useNotesUploadsFolder";
import { useParentDirectoryPicker } from "@/composables/useParentDirectoryPicker";
import { DEFAULT_UPLOADS_FOLDER_LABEL } from "@/features/notes/uploads-folder";
import { updateNotesSettings } from "@/mutations/settings";
import { useSettingsStore } from "@/stores/settings";

import SettingsChip from "./SettingsChip.vue";
import SettingsSection from "./SettingsSection.vue";

const settingsStore = useSettingsStore();
const toast = useAppToast("folders");

const { folderId, isDefault, isPending, label: folderLabel } = useNotesUploadsFolder();
const { mutateAsync: saveNotesSettings, asyncStatus } = updateNotesSettings();

const isSaving = computed(() => asyncStatus.value === "loading");

const { parentDirectoryOptions, isLoadingParentDirs, searchParentDirectory } =
  useParentDirectoryPicker();

const isOpen = computed({
  get: () => settingsStore.isNotesSectionOpen,
  set: (value: boolean) => settingsStore.setNotesSectionOpen(value),
});

const save = async (attachmentsFolderId: string | null) => {
  try {
    await saveNotesSettings({ attachmentsFolderId });
  } catch (error) {
    toast.error("Couldn't change the uploads folder", error);
  }
};

// The menu has no clear button: no choice means the default folder, which the reset gives back.
const selectedId = computed({
  get: () => folderId.value ?? undefined,
  set: (value: string | null | undefined) => {
    if (!value || value === folderId.value) return;

    void save(value);
  },
});

const handleReset = () => {
  void save(null);
};
</script>

<template>
  <SettingsSection
    v-model:open="isOpen"
    icon="i-lucide-notebook-pen"
    title="Notes"
    description="Where files added in the note editor are saved"
    :modified="!isDefault"
    @reset="handleReset"
  >
    <template #summary>
      <SettingsChip>{{ folderLabel }}</SettingsChip>
    </template>

    <div v-if="isPending" class="flex h-16 items-center justify-center text-gray-500">
      <BlockSpinner :size="20" aria-label="Loading notes settings" />
    </div>

    <div v-else class="space-y-6">
      <UFormField
        label="Uploads folder"
        description="Files pasted, dropped or uploaded into a note are saved here and embedded where you added them. Upload to… picks another folder for one upload. Moving files later keeps their embeds working."
        name="notes-uploads-folder"
      >
        <USelectMenu
          v-model="selectedId"
          :items="parentDirectoryOptions"
          :loading="isLoadingParentDirs"
          :disabled="isSaving"
          placeholder="Search folders…"
          value-key="id"
          label-key="label"
          :debounce="300"
          class="w-full max-w-md"
          @update:search-term="searchParentDirectory"
        >
          <template #default>
            <span class="flex min-w-0 items-center gap-2">
              <BlockSpinner v-if="isSaving" :size="14" aria-label="Saving" class="text-gray-500" />
              <UIcon
                v-else
                name="i-lucide-folder"
                class="size-4 shrink-0 text-gray-500 dark:text-gray-500"
              />
              <span class="truncate text-gray-900 dark:text-gray-100">{{ folderLabel }}</span>
            </span>
          </template>

          <template #empty>
            <span class="text-sm text-gray-600 dark:text-gray-400">
              Type to search your folders
            </span>
          </template>
        </USelectMenu>
      </UFormField>

      <p class="text-xs text-gray-600 dark:text-gray-400">
        <template v-if="folderId === null">
          The default. The folder is made the first time you add a file to a note.
        </template>
        <template v-else-if="isDefault">The default folder.</template>
        <template v-else>Reset to go back to {{ DEFAULT_UPLOADS_FOLDER_LABEL }}.</template>
      </p>
    </div>
  </SettingsSection>
</template>
