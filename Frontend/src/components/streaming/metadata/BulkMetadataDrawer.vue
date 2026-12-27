<template>
  <UDrawer
    :open="open"
    title="Edit metadata"
    :description="description"
    :direction="isMobile ? 'bottom' : 'right'"
    :handle-only="!isMobile"
    :ui="drawerUi"
    @update:open="onOpenChange"
  >
    <template #content>
      <form class="flex min-h-0 w-full flex-col md:w-[28rem]" @submit.prevent="onSubmit">
        <header
          class="flex shrink-0 flex-col gap-4 border-b border-gray-200/70 px-4 pt-2 pb-5 md:px-6 md:pt-6 dark:border-gray-700/70"
        >
          <p class="text-sm font-medium text-gray-600 dark:text-gray-400">Edit metadata</p>

          <MetadataPreview
            :files="files"
            :title="preview('title')"
            :artist="preview('artist')"
            :album="preview('album')"
          />
        </header>

        <div
          class="flex min-h-0 flex-1 flex-col gap-5 overflow-y-auto overscroll-contain px-4 py-5 md:px-6"
        >
          <UFormField
            v-for="field in fields"
            :key="field.key"
            :label="field.label"
            :hint="field.hint"
            :name="`bulk-${field.key}`"
          >
            <UInput
              v-model="form[field.key]"
              class="w-full"
              size="lg"
              :icon="field.icon"
              :placeholder="field.placeholder"
            />
          </UFormField>
        </div>

        <footer
          class="flex shrink-0 flex-col gap-3 border-t border-gray-200/70 px-4 py-4 md:px-6 dark:border-gray-700/70"
        >
          <p class="text-sm text-gray-600 dark:text-gray-400">{{ summary }}</p>

          <div class="flex justify-end gap-2">
            <UButton color="neutral" variant="outline" label="Cancel" @click="emit('close')" />
            <UButton
              type="submit"
              color="primary"
              label="Apply"
              :loading="isSaving"
              :disabled="!isSubmittable || isSaving"
            />
          </div>
        </footer>
      </form>
    </template>
  </UDrawer>
</template>

<script setup lang="ts">
import { breakpointsTailwind, useBreakpoints } from "@vueuse/core";
import { computed, reactive, ref, watch } from "vue";

import type { MediaFileDto } from "@/api/streaming";
import type { MetadataChange } from "@/types/metadata-change";

import { useAppToast } from "@/composables/useAppToast";
import { bulkUpdateFileMetadata } from "@/mutations/files";
import { chunkArray } from "@/utils/chunk";
import { formatCount } from "@/utils/count";
import { glassDrawerContent } from "@/utils/modal-ui";

import MetadataPreview from "./MetadataPreview.vue";

const BULK_CHUNK_SIZE = 100;

type FieldKey = "artist" | "album" | "title";

const LABELS: Record<FieldKey, string> = { album: "Album", artist: "Artist", title: "Title" };

const EMPTY: Record<FieldKey, string> = {
  album: "Unknown album",
  artist: "Unknown artist",
  title: "Untitled",
};

const NAME_LIST = new Intl.ListFormat("en-GB", { type: "conjunction" });

const { open, files } = defineProps<{
  open: boolean;
  files: MediaFileDto[];
}>();

const emit = defineEmits<{
  close: [];
  applied: [change: MetadataChange, edited: MediaFileDto[]];
}>();

const breakpoints = useBreakpoints(breakpointsTailwind);
const isMobile = breakpoints.smaller("md");

const drawerUi = computed(() => {
  if (isMobile.value) return { content: `${glassDrawerContent} max-h-[88dvh] rounded-t-2xl` };

  return { content: glassDrawerContent };
});

const appToast = useAppToast("metadata");
const { mutateAsync: bulkMutate } = bulkUpdateFileMetadata();
const isSaving = ref(false);

const onOpenChange = (value: boolean) => {
  if (!value) emit("close");
};

const isSingle = computed(() => files.length === 1);
const isVideo = computed(() => files[0]?.isVideo ?? false);

const countLabel = computed(() => formatCount(files.length, isVideo.value ? "video" : "song"));

const description = computed(() => {
  if (isSingle.value) return files[0].title || files[0].fileName;

  return countLabel.value;
});

const distinctValues = (key: FieldKey): string[] => {
  const values = new Set<string>();
  for (const file of files) {
    const value = file[key]?.trim();
    if (value) values.add(value);
  }
  return [...values];
};

/** What the files have now: one value, a count like "3 artists", or nothing. */
const currentLabel = (key: FieldKey): string => {
  const values = distinctValues(key);
  if (values.length > 1) return formatCount(values.length, key);

  return values[0] ?? "";
};

// A value some files lack stays out of the field, so typing it in counts as a change.
const sharedValue = (key: FieldKey): string => {
  const [value = ""] = distinctValues(key);
  if (files.every((file) => file[key]?.trim() === value)) return value;

  return "";
};

const form = reactive<Record<FieldKey, string>>({ artist: "", album: "", title: "" });
const initial = reactive<Record<FieldKey, string>>({ artist: "", album: "", title: "" });

const resetForm = () => {
  for (const key of ["artist", "album", "title"] as const) {
    initial[key] = sharedValue(key);
    form[key] = initial[key];
  }
};

watch(
  () => open,
  (isOpen) => {
    if (isOpen) resetForm();
  },
  { immediate: true },
);

const preview = (key: FieldKey) => form[key].trim() || currentLabel(key);

const titleIcon = computed(() => (isVideo.value ? "i-lucide-film" : "i-lucide-music"));

// Several files rarely share a title, so for them it comes last, with a warning.
const fields = computed(() => {
  const title = {
    hint: isSingle.value ? undefined : "Gives every file the same title",
    icon: titleIcon.value,
    key: "title" as FieldKey,
  };
  const artist = { hint: undefined, icon: "i-lucide-user-round", key: "artist" as FieldKey };
  const album = { hint: undefined, icon: "i-lucide-disc-3", key: "album" as FieldKey };
  const ordered = isSingle.value ? [title, artist, album] : [artist, album, title];

  return ordered.map((field) => ({
    ...field,
    label: LABELS[field.key],
    placeholder: currentLabel(field.key) || EMPTY[field.key],
  }));
});

const patchFor = (key: FieldKey): string | undefined => {
  const trimmed = form[key].trim();
  if (!trimmed || trimmed === initial[key]) return undefined;
  return trimmed;
};

// Unchanged fields stay out, because the list copies this patch onto its own rows.
const patch = computed(() => {
  const changes: MetadataChange["patch"] = {};

  for (const { key } of fields.value) {
    const value = patchFor(key);
    if (value !== undefined) changes[key] = value;
  }

  return changes;
});

const isSubmittable = computed(() => Object.keys(patch.value).length > 0);

const summary = computed(() => {
  if (!isSubmittable.value) return "Fields left blank keep what they have now.";

  const changed = NAME_LIST.format(Object.keys(patch.value));
  if (isSingle.value) return `Changes the ${changed}.`;

  return `Changes the ${changed} of ${countLabel.value}.`;
});

const onSubmit = async () => {
  if (!isSubmittable.value || isSaving.value) return;
  isSaving.value = true;
  // The drawer can be closed and opened for other files before this save finishes.
  const edited = files;
  const changes = patch.value;
  const progress = appToast.track(`Updating ${formatCount(edited.length, "track")}…`);
  try {
    const updatedIds: string[] = [];
    let failed = 0;
    const chunks = chunkArray(
      edited.map((file) => file.fileId),
      BULK_CHUNK_SIZE,
    );
    for (const chunk of chunks) {
      try {
        const response = await bulkMutate({ fileIds: chunk, ...changes });
        for (const result of response.results) {
          if (result.success) updatedIds.push(result.fileId);
          else failed += 1;
        }
      } catch {
        failed += chunk.length;
      }
    }

    const succeeded = updatedIds.length;
    if (failed === 0) {
      progress.succeed(`Updated ${formatCount(succeeded, "track")}`);
    } else if (succeeded === 0) {
      progress.fail(
        `Couldn't update ${formatCount(failed, "track")}`,
        "None of the changes were saved.",
      );
    } else {
      progress.warn(
        `Updated ${succeeded} of ${succeeded + failed} tracks`,
        `${formatCount(failed, "track")} kept their old details.`,
      );
    }
    emit("applied", { fileIds: updatedIds, patch: changes }, edited);
  } catch (error) {
    progress.fail("Couldn't update the selected tracks", error);
  } finally {
    isSaving.value = false;
  }
};
</script>
