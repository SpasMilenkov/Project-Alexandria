<script setup lang="ts">
import { computed } from "vue";

import type { UploadKind } from "@/composables/useUploadLauncher";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import { HomeQuickUploadStyle } from "@/enums/home-widget";

const STYLE_CLASSES: Record<HomeQuickUploadStyle, string> = {
  [HomeQuickUploadStyle.DropZone]: "upload-drop-zone",
  [HomeQuickUploadStyle.Actions]: "upload-actions",
  [HomeQuickUploadStyle.Pulse]: "upload-pulse",
};

const ACTIONS: { kind: UploadKind; name: string; verb: string; noun: string; icon: string }[] = [
  { kind: "File", name: "Upload files", verb: "Upload", noun: "files", icon: "i-lucide-file-up" },
  {
    kind: "Directory",
    name: "Upload folder",
    verb: "Upload",
    noun: "folder",
    icon: "i-lucide-folder-up",
  },
  { kind: "Archive", name: "Extract ZIP", verb: "Extract", noun: "ZIP", icon: "i-lucide-archive" },
];

const {
  uploadStyle,
  over = false,
  preparing = false,
  disabled = false,
} = defineProps<{
  uploadStyle: HomeQuickUploadStyle;
  over?: boolean;
  preparing?: boolean;
  disabled?: boolean;
}>();

const emit = defineEmits<{ upload: [kind: UploadKind] }>();

const uploadMenu = computed(() => [
  {
    label: "Upload files",
    icon: "i-lucide-file-up",
    disabled,
    onSelect: () => emit("upload", "File"),
  },
  {
    label: "Upload folder",
    icon: "i-lucide-folder-up",
    disabled,
    onSelect: () => emit("upload", "Directory"),
  },
  {
    label: "Extract ZIP archive",
    icon: "i-lucide-archive",
    disabled,
    onSelect: () => emit("upload", "Archive"),
  },
]);

const busy = computed(() => over || preparing);

const heading = computed(() => {
  if (preparing) return "Preparing your files…";
  if (over) return "Release to upload";

  return "Drop files or folders here";
});
</script>

<template>
  <div
    class="upload-body flex min-h-0 min-w-0 flex-1 flex-col text-gray-900 dark:text-gray-100"
    :data-drag-over="over"
    :class="[STYLE_CLASSES[uploadStyle], { 'upload-over': over }]"
  >
    <!-- Covers the whole card, title and padding included, so a drop lands anywhere on it. -->
    <div class="upload-surface absolute inset-0" aria-hidden="true" />

    <div class="upload-stage relative min-h-0 min-w-0 flex-1">
      <div
        v-if="uploadStyle === HomeQuickUploadStyle.Actions"
        v-show="!busy"
        class="upload-tiles absolute inset-0"
      >
        <button
          v-for="action in ACTIONS"
          :key="action.kind"
          type="button"
          class="upload-tile"
          :class="{ 'upload-tile-main': action.kind === 'File' }"
          :aria-label="action.name"
          :title="action.name"
          :disabled="disabled"
          @click="emit('upload', action.kind)"
        >
          <span class="tile-mark" aria-hidden="true">
            <UIcon :name="action.icon" class="size-1/2" />
          </span>
          <span class="tile-label font-medium">
            <span class="tile-verb">{{ action.verb }}</span>
            <span class="tile-noun">{{ action.noun }}</span>
          </span>
        </button>
      </div>

      <div
        v-if="uploadStyle !== HomeQuickUploadStyle.Actions || busy"
        class="upload-layout absolute inset-0"
      >
        <div v-if="uploadStyle === HomeQuickUploadStyle.Pulse" class="upload-dial">
          <span class="pulse-ring pulse-first" aria-hidden="true" />
          <span class="pulse-ring pulse-second" aria-hidden="true" />

          <button
            type="button"
            class="pulse-target"
            aria-label="Upload files"
            title="Upload files"
            :disabled="disabled"
            @click="emit('upload', 'File')"
          >
            <BlockSpinner v-if="preparing" :size="32" />
            <UIcon v-else name="i-lucide-cloud-upload" class="size-2/5" />
          </button>
        </div>

        <span v-else class="upload-icon" :class="{ 'text-primary': over }" aria-hidden="true">
          <BlockSpinner v-if="preparing" :size="28" />
          <UIcon v-else name="i-lucide-cloud-upload" class="size-full" />
        </span>

        <div class="upload-copy min-w-0" :role="busy ? 'status' : undefined">
          <p class="upload-heading font-semibold">{{ heading }}</p>
          <p v-if="!busy" class="upload-hint text-gray-600 dark:text-gray-400">
            Files go to your library root.
          </p>
        </div>

        <div
          v-if="uploadStyle !== HomeQuickUploadStyle.Actions"
          class="upload-controls flex shrink-0 items-center gap-2"
        >
          <UButton
            v-if="uploadStyle === HomeQuickUploadStyle.DropZone"
            class="whitespace-nowrap"
            color="primary"
            variant="solid"
            :disabled="disabled"
            @click="emit('upload', 'File')"
            >Upload files</UButton
          >

          <UDropdownMenu :items="uploadMenu" :content="{ align: 'end' }">
            <UButton
              class="justify-center"
              color="neutral"
              :variant="uploadStyle === HomeQuickUploadStyle.Pulse ? 'ghost' : 'outline'"
              icon="i-lucide-ellipsis"
              aria-label="More upload options"
              :disabled="disabled"
            />
          </UDropdownMenu>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.upload-stage {
  container: upload-stage / size;
}

.upload-over .upload-surface {
  background: color-mix(in srgb, var(--ui-primary) 10%, transparent);
}

.upload-layout {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: clamp(0.5rem, 5cqb, 1.25rem);
  text-align: center;
}

.upload-icon {
  --icon: clamp(1.75rem, min(20cqb, 28cqi), 4.5rem);
  display: grid;
  place-items: center;
  flex-shrink: 0;
  width: var(--icon);
  height: var(--icon);
}

.upload-copy {
  padding-inline: 0.75rem;
}

.upload-heading {
  font-size: clamp(0.8125rem, min(5cqi, 7cqb), 1.5rem);
  line-height: 1.3;
  text-wrap: balance;
}

.upload-hint {
  margin-top: 0.25rem;
  font-size: clamp(0.75rem, min(4cqb, 4cqi), 0.875rem);
  text-wrap: balance;
}

/* Actions: three tiles share the card. Files is the main one, so it gets the top row. */
.upload-tiles {
  display: grid;
  grid-template: repeat(2, minmax(0, 1fr)) / repeat(2, minmax(0, 1fr));
  gap: 0.5rem;
}

.upload-tile {
  --mark: clamp(2rem, min(24cqb, 12cqi), 5rem);
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 0.5rem;
  min-width: 0;
  border-radius: calc(var(--ui-radius) * 3);
  background: var(--ui-bg-elevated);
}

.upload-tile:hover {
  background: var(--ui-bg-accented);
}

.upload-tile:focus-visible {
  outline: 2px solid var(--ui-primary);
  outline-offset: -2px;
}

.upload-tile-main {
  grid-column: 1 / -1;
}

.tile-mark {
  display: grid;
  place-items: center;
  flex-shrink: 0;
  width: var(--mark);
  height: var(--mark);
  border-radius: 50%;
  background: var(--ui-bg-accented);
}

.upload-tile-main .tile-mark {
  color: var(--ui-text-inverted);
  background: var(--ui-primary);
}

.tile-label {
  display: flex;
  gap: 0.25em;
  font-size: clamp(0.75rem, min(4cqi, 7cqb), 1.125rem);
  line-height: 1.25;
}

/* Pulse: one round target, with everything else in the menu in the corner. */
.upload-pulse .upload-controls {
  position: absolute;
  top: 0;
  right: 0;
}

.upload-dial {
  position: relative;
  flex-shrink: 0;
  width: min(100cqi, 100cqb - 4.75rem, 18rem);
  aspect-ratio: 1;
}

/* The gap around the target is the room the rings grow into. */
.pulse-target,
.pulse-ring {
  position: absolute;
  inset: 9%;
  border-radius: 50%;
}

.pulse-target {
  display: grid;
  place-items: center;
  background: color-mix(in srgb, var(--ui-primary) 16%, var(--ui-bg));
}

.pulse-target:hover,
.upload-over .pulse-target {
  color: var(--ui-text-inverted);
  background: var(--ui-primary);
}

.pulse-target:focus-visible {
  outline: 2px solid var(--ui-primary);
  outline-offset: 2px;
}

.pulse-ring {
  border: 2px solid var(--ui-primary);
  opacity: 0;
}

.upload-over .pulse-ring {
  animation: upload-pulse 1.6s ease-out infinite;
}

.upload-over .pulse-second {
  animation-delay: 0.8s;
}

@keyframes upload-pulse {
  from {
    transform: scale(1);
    opacity: 0.7;
  }
  to {
    transform: scale(1.2);
    opacity: 0;
  }
}

/* Tall cards stack the tiles. */
@container upload-stage (max-aspect-ratio: 1 / 2) {
  .upload-tiles {
    grid-template: repeat(3, minmax(0, 1fr)) / minmax(0, 1fr);
  }
}

/* Wide cards put them side by side, and so do cards too low for two rows. */
@container upload-stage ((min-aspect-ratio: 8 / 5) or (max-height: 135px)) {
  .upload-tiles {
    grid-template: minmax(0, 1fr) / repeat(3, minmax(0, 1fr));
  }

  .upload-tile-main {
    grid-column: auto;
  }
}

@container upload-stage (max-height: 180px) {
  .upload-hint {
    display: none;
  }

  .upload-dial {
    width: min(85cqi, 100cqb);
  }
}

/* The words need two lines each here. */
@container upload-stage (max-width: 200px) and (min-height: 181px) {
  .upload-dial {
    width: min(100cqi, 100cqb - 6rem);
  }
}

/* The verb is dropped where it would not fit next to the noun. */
@container upload-stage (max-width: 340px) and (min-aspect-ratio: 1 / 2) {
  .tile-verb {
    display: none;
  }

  .tile-noun::first-letter {
    text-transform: uppercase;
  }
}

/* The dial fills the card, so the words are left to screen readers. */
@container upload-stage (max-width: 299px) and (max-height: 180px) {
  .upload-pulse .upload-copy {
    position: absolute;
    width: 1px;
    height: 1px;
    overflow: hidden;
    clip-path: inset(50%);
  }
}

@container upload-stage (max-height: 115px) {
  .upload-drop-zone .upload-icon {
    display: none;
  }
}

@container upload-stage (min-width: 300px) and (min-aspect-ratio: 8 / 5) {
  .upload-pulse .upload-layout {
    flex-direction: row;
    gap: clamp(0.5rem, 2.5cqi, 1.5rem);
    text-align: left;
  }

  .upload-pulse .upload-dial {
    width: min(38cqi, 100cqb, 18rem);
  }

  .upload-pulse .upload-heading {
    font-size: clamp(0.875rem, min(3.5cqi, 12cqb), 1.5rem);
  }
}

@container upload-stage (min-width: 440px) and (max-height: 180px) {
  .upload-drop-zone .upload-layout {
    flex-direction: row;
    gap: 0.75rem;
    text-align: left;
  }

  .upload-drop-zone .upload-icon {
    --icon: clamp(2rem, 36cqb, 3rem);
    display: grid;
  }

  .upload-heading {
    font-size: 1rem;
  }

  .upload-hint {
    display: block;
  }
}

@media (prefers-reduced-motion: reduce) {
  .upload-over .pulse-ring {
    animation: none;
  }
}
</style>
