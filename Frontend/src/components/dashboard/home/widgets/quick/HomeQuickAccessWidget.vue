<script setup lang="ts">
import { useQueryCache } from "@pinia/colada";
import { computed, defineAsyncComponent, ref, watch } from "vue";
import { useRouter } from "vue-router";

import type { FileResult } from "@/api/file";
import type { HomeWidget } from "@/types/home";

import { isAuthError } from "@/api/shuffle";
import HomeWidgetDataState from "@/components/dashboard/home/grid/HomeWidgetDataState.vue";
import { useHomeWidgetQuery } from "@/composables/useHomeWidgetPreview";
import {
  HOME_WIDGET_QUERY_KEYS,
  homeFavoriteFiles,
  homeFavoriteFolders,
} from "@/queries/home-widgets";
import { STATUS_QUERY_KEYS } from "@/queries/status";
import { useHomeStore } from "@/stores/home";
import { useTabStore } from "@/stores/tab";

import HomeQuickAccessDisplay from "./HomeQuickAccessDisplay.vue";

const FileDetailsDrawer = defineAsyncComponent(
  () => import("@/components/dashboard/file-system/FileDetailsDrawer.vue"),
);

const { widget } = defineProps<{ widget: HomeWidget }>();

const store = useHomeStore();
const tabs = useTabStore();
const router = useRouter();
const cache = useQueryCache();

const activeFile = ref<FileResult | null>(null);
const detailsMounted = ref(false);

watch(
  () => store.ownerEpoch,
  () => {
    activeFile.value = null;
    detailsMounted.value = false;
  },
);

const session = computed(() => ({ userId: store.ownerId ?? "", epoch: store.ownerEpoch }));

const foldersQuery = useHomeWidgetQuery(
  () => homeFavoriteFolders(session.value),
  (preview) => ({ ...session.value, value: preview.folders }),
);

const filesQuery = useHomeWidgetQuery(
  () => homeFavoriteFiles(session.value),
  (preview) => ({ ...session.value, value: preview.files }),
);

const isCurrentSession = (response: { userId: string; epoch: number }) =>
  response.userId === store.ownerId && response.epoch === store.ownerEpoch;

const favorites = computed(() => {
  const folders = foldersQuery.data.value;
  const files = filesQuery.data.value;

  if (!folders || !files || !isCurrentSession(folders) || !isCurrentSession(files)) return null;

  return { folders: folders.value.items, files: files.value.items };
});

const isEmpty = computed(
  () => favorites.value && !favorites.value.folders.length && !favorites.value.files.length,
);

const authPending = computed(
  () => isAuthError(foldersQuery.error.value) || isAuthError(filesQuery.error.value),
);

const hasError = computed(() => Boolean(foldersQuery.error.value || filesQuery.error.value));

const retry = () => Promise.allSettled([foldersQuery.refresh(), filesQuery.refresh()]);

const openFolder = (id: string, name: string) => {
  if (store.isEditing) return;

  tabs.createTab(id);
  if (tabs.activeTabId) tabs.updateTabTitle(tabs.activeTabId, name);

  void router.push("/dashboard");
};

const openFile = (file: FileResult) => {
  if (store.isEditing) return;

  detailsMounted.value = true;
  activeFile.value = file;
};

const refreshHomeData = () =>
  Promise.allSettled([
    cache.invalidateQueries({ key: HOME_WIDGET_QUERY_KEYS.filesOwner(store.ownerId ?? "") }),
    cache.invalidateQueries({ key: STATUS_QUERY_KEYS.myStorage() }),
  ]);
</script>

<template>
  <div
    class="quick-access-widget flex min-h-0 flex-1 flex-col"
    :class="{ 'pointer-events-none': store.isEditing }"
  >
    <HomeWidgetDataState
      :loading="authPending || (!favorites && !hasError)"
      :failed="!favorites && hasError"
      @retry="retry"
    >
      <div
        v-if="isEmpty"
        class="flex min-h-0 flex-1 flex-col items-center justify-center gap-2 text-center"
      >
        <UIcon name="i-lucide-star" class="size-8 shrink-0 text-gray-500 dark:text-gray-500" />
        <p class="text-sm font-medium text-gray-900 dark:text-gray-100">No favorites yet</p>
        <p class="access-empty-hint text-xs text-gray-600 dark:text-gray-400">
          Add favorites from a file or folder's menu in File Explorer.
        </p>

        <UButton
          class="access-empty-action"
          to="/dashboard"
          color="neutral"
          variant="outline"
          size="sm"
          :disabled="store.isEditing"
          >Browse files</UButton
        >
      </div>

      <HomeQuickAccessDisplay
        v-else-if="favorites"
        :folders="favorites.folders"
        :files="favorites.files"
        :access-style="widget.options.quickAccessStyle"
        :disabled="store.isEditing"
        @open-folder="openFolder"
        @open-file="openFile"
      />
    </HomeWidgetDataState>
  </div>

  <FileDetailsDrawer
    v-if="detailsMounted"
    v-model:file="activeFile"
    @file-trashed="refreshHomeData"
    @file-restored="refreshHomeData"
  />
</template>

<style scoped>
@container home-widget (max-height: 200px) {
  .access-empty-hint,
  .access-empty-action {
    display: none;
  }
}
</style>
