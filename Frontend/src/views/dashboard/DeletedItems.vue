<template>
  <div class="flex h-full w-full flex-1 flex-col gap-3 p-3">
    <header
      class="flex shrink-0 flex-wrap items-center gap-3 rounded-xl border border-gray-200/70 px-4 py-3 frosted-glass glass-surface-strong md:flex-nowrap md:px-5 dark:border-gray-700/70"
    >
      <div class="flex min-w-0 items-center gap-2.5">
        <UIcon name="i-lucide-trash-2" class="h-5 w-5 shrink-0 text-gray-600 dark:text-gray-400" />
        <h1 class="truncate text-xl font-semibold text-gray-900 dark:text-gray-100">Trash</h1>
        <UBadge v-if="!isPending" color="neutral" variant="subtle" size="sm">
          {{ totalCount }}
        </UBadge>
      </div>

      <UInput
        v-model="searchQuery"
        placeholder="Search deleted items..."
        aria-label="Search deleted items"
        icon="i-lucide-search"
        class="order-last w-full md:order-none md:ml-4 md:max-w-md md:flex-1"
      >
        <template v-if="searchQuery" #trailing>
          <UButton
            variant="ghost"
            color="neutral"
            size="xs"
            icon="i-lucide-x"
            square
            class="justify-center"
            aria-label="Clear search"
            @click="searchQuery = ''"
          />
        </template>
      </UInput>

      <div class="ml-auto flex shrink-0 items-center gap-2">
        <USelect
          v-model="daysFilter"
          :items="DAYS_FILTER_OPTIONS"
          size="sm"
          class="w-36"
          aria-label="Deleted within"
        />

        <UTooltip text="Refresh">
          <UButton
            variant="ghost"
            color="neutral"
            size="sm"
            icon="i-lucide-refresh-cw"
            square
            class="justify-center"
            aria-label="Refresh"
            :loading="isFetching"
            @click="refresh"
          />
        </UTooltip>
      </div>
    </header>

    <section
      aria-label="Deleted items"
      class="flex min-h-0 flex-1 flex-col overflow-hidden rounded-[14px] border border-gray-200/70 frosted-glass glass-surface dark:border-gray-700/70"
    >
      <div
        v-if="hasResults"
        class="flex min-h-12 shrink-0 items-center justify-between gap-3 border-b border-gray-200/70 px-4 py-2 dark:border-gray-700/70"
      >
        <UCheckbox
          :model-value="masterState"
          :label="selectionLabel"
          size="sm"
          :disabled="isRestoring"
          :ui="{ label: 'text-gray-900 dark:text-gray-100' }"
          @update:model-value="toggleSelectAll"
        />

        <Transition
          enter-active-class="transition-all duration-200 ease-out"
          enter-from-class="opacity-0"
          leave-active-class="transition-all duration-150 ease-in"
          leave-to-class="opacity-0"
        >
          <div v-if="hasSelection" class="flex shrink-0 items-center gap-2">
            <UButton
              size="sm"
              color="neutral"
              variant="ghost"
              :disabled="isRestoring"
              @click="selection.clear"
            >
              Clear
            </UButton>

            <UButton
              size="sm"
              color="primary"
              icon="i-lucide-rotate-ccw"
              :loading="isRestoring"
              @click="restoreSelected"
            >
              Restore
            </UButton>
          </div>
        </Transition>
      </div>

      <div class="min-h-0 flex-1 overflow-y-auto" :class="{ 'flex flex-col': isEmpty }">
        <div v-if="isPending" class="flex justify-center py-16">
          <BlockSpinner :size="24" aria-label="Loading deleted items" class="text-gray-500" />
        </div>

        <div
          v-else-if="visibleError"
          class="flex flex-col items-center gap-3 px-4 py-16 text-center"
        >
          <UIcon
            name="i-lucide-triangle-alert"
            class="h-12 w-12 text-gray-400 dark:text-gray-600"
          />

          <div class="space-y-1">
            <h2 class="text-sm font-medium text-gray-900 dark:text-gray-100">
              Couldn't load deleted items
            </h2>
            <p class="text-xs text-gray-600 dark:text-gray-400">
              Something went wrong while loading. Try again in a moment.
            </p>
          </div>

          <UButton color="neutral" variant="outline" size="sm" @click="refresh">
            Try again
          </UButton>
        </div>

        <EmptyStatePanel v-else-if="!hasResults" :panel="false">
          <template #ghost>
            <TrashGhost />
          </template>

          <GlassEmptyState
            :icon="emptyState.icon"
            :title="emptyState.title"
            :description="emptyState.message"
            class="m-auto"
          >
            <UButton
              v-if="emptyState.action"
              color="neutral"
              variant="outline"
              class="rounded-full px-5"
              @click="emptyState.action.run"
            >
              {{ emptyState.action.label }}
            </UButton>
          </GlassEmptyState>
        </EmptyStatePanel>

        <template v-else>
          <div
            aria-hidden="true"
            class="hidden gap-4 border-b border-gray-200/70 px-4 py-2 text-xs font-medium text-gray-600 lg:grid dark:border-gray-700/70 dark:text-gray-400"
            :class="TRASH_COLUMNS"
          >
            <span>Name</span>
            <span>Was in</span>
            <span class="text-right">Deleted</span>
            <span class="text-right">Time left</span>
            <span class="text-right">Size</span>
          </div>

          <ul class="divide-y divide-gray-200/70 dark:divide-gray-700/70">
            <TrashNode
              v-for="item in rows"
              :key="item.id"
              :item="item"
              :selection="selection"
              :disabled="isRestoring"
            />
          </ul>
        </template>
      </div>

      <div
        v-if="pageCount > 1"
        class="flex shrink-0 justify-center border-t border-gray-200/70 px-4 py-2 dark:border-gray-700/70"
      >
        <UPagination
          v-model:page="currentPage"
          :total="totalCount"
          :items-per-page="PAGE_SIZE"
          :sibling-count="1"
          :disabled="isRestoring"
          size="sm"
        />
      </div>
    </section>
  </div>
</template>

<script setup lang="ts">
import { getLocalTimeZone, today } from "@internationalized/date";
import { useQuery, useQueryCache } from "@pinia/colada";
import { watchDebounced } from "@vueuse/core";
import { computed, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";

import type { TrashItem } from "@/api/trash";

import { isAuthError } from "@/api/errors";
import BlockSpinner from "@/components/common/BlockSpinner.vue";
import EmptyStatePanel from "@/components/common/EmptyStatePanel.vue";
import GlassEmptyState from "@/components/common/GlassEmptyState.vue";
import TrashGhost from "@/components/dashboard/trash/TrashGhost.vue";
import TrashNode from "@/components/dashboard/trash/TrashNode.vue";
import { type AppToastOptions, useAppToast } from "@/composables/useAppToast";
import { useTrashSelection } from "@/composables/useTrashSelection";
import { describeExplorerItems } from "@/features/toast/format";
import { TRASH_COLUMNS } from "@/features/trash/columns";
import {
  describeTrashItems,
  describeWhereRestored,
  folderToOpen,
  hidingFolder,
  isInsideAny,
} from "@/features/trash/restored";
import { restoreDirectories } from "@/mutations/directories";
import { restoreFiles } from "@/mutations/files";
import { invalidateTrash, trashList } from "@/queries/trash";
import { useTabStore } from "@/stores/tab";
import { logger } from "@/utils/logger";
import { formatBytes } from "@/utils/size";

const DEFAULT_DAYS = 30;
const PAGE_SIZE = 25;
const NOTHING_RESTORED =
  "There was nothing left to restore. It may be back already, or its 30 days are over.";
const SOME_NOT_RESTORED = "The rest may be back already, or its 30 days are over.";

const DAYS_FILTER_OPTIONS = [
  { label: "Last 7 days", value: 7 },
  { label: "Last 14 days", value: 14 },
  { label: "Last 30 days", value: DEFAULT_DAYS },
];

const toast = useAppToast("trash");
const queryCache = useQueryCache();
const tabStore = useTabStore();

const route = useRoute();
const router = useRouter();

// Opening a deleted item from the search brings its name along.
const nameFromAddress = computed(() => {
  const name = route.query.search;

  if (typeof name === "string") return name;

  return "";
});

const searchQuery = ref(nameFromAddress.value);
const debouncedSearch = ref(nameFromAddress.value);
const daysFilter = ref(DEFAULT_DAYS);
const currentPage = ref(1);
const isRestoring = ref(false);

const selection = useTrashSelection();

// The server already stops at the 30 days an item stays restorable.
const deletedAfter = computed(() => {
  if (daysFilter.value === DEFAULT_DAYS) return undefined;

  return today(getLocalTimeZone()).subtract({ days: daysFilter.value }).toString();
});

const nameContains = computed(() => debouncedSearch.value.trim() || undefined);

const list = useQuery(() => ({
  ...trashList({
    deletedAfter: deletedAfter.value,
    nameContains: nameContains.value,
    page: currentPage.value,
    pageSize: PAGE_SIZE,
  }),
  placeholderData: (prev) => prev,
}));

const { mutateAsync: restoreFilesAsync } = restoreFiles();
const { mutateAsync: restoreDirectoriesAsync } = restoreDirectories();

const rows = computed(() => list.data.value?.items ?? []);
const totalCount = computed(() => list.data.value?.totalCount ?? 0);
const pageCount = computed(() => list.data.value?.totalPages ?? 0);

const hasResults = computed(() => rows.value.length > 0);

// Restoring everything on the last page leaves it empty until the page before it has loaded.
const isPastTheEnd = computed(() => !hasResults.value && totalCount.value > 0);
const isPending = computed(() => list.isPending.value || isPastTheEnd.value);
const isFetching = computed(() => list.isLoading.value);

const visibleError = computed(() => {
  const err = list.error.value;

  if (!err || isAuthError(err)) return null;

  return err;
});

const isEmpty = computed(() => !isPending.value && !visibleError.value && !hasResults.value);

const hasSelection = computed(() => selection.items.value.length > 0);

const masterState = computed<boolean | "indeterminate">(() => {
  if (!hasSelection.value) return false;

  if (rows.value.every((item) => selection.stateOf(item) === "checked")) return true;

  return "indeterminate";
});

const selectionLabel = computed(() => {
  if (!hasSelection.value) return "Select all";

  const { directories, files, size } = selection.totals.value;

  return `${describeExplorerItems(files, directories)} selected · ${formatBytes(size)}`;
});

const emptyState = computed(() => {
  const lookedBack = `in the last ${daysFilter.value} days`;

  if (nameContains.value) {
    return {
      action: {
        label: "Clear search",
        run: () => {
          searchQuery.value = "";
        },
      },
      icon: "i-lucide-search",
      message: `Nothing matching "${nameContains.value}" was deleted ${lookedBack}.`,
      title: "No matches",
    };
  }

  if (daysFilter.value !== DEFAULT_DAYS) {
    return {
      action: {
        label: `Look back ${DEFAULT_DAYS} days`,
        run: () => {
          daysFilter.value = DEFAULT_DAYS;
        },
      },
      icon: "i-lucide-calendar",
      message: `Nothing has been deleted ${lookedBack}.`,
      title: "No deleted items",
    };
  }

  return {
    action: null,
    icon: "i-lucide-trash-2",
    message: `Nothing has been deleted ${lookedBack}. Deleted items show up here so you can restore them.`,
    title: "Trash is empty",
  };
});

const toggleSelectAll = () => {
  if (masterState.value === true) {
    selection.clear();
    return;
  }

  for (const item of rows.value) selection.select(item);
};

const refresh = () => {
  invalidateTrash(queryCache);
};

interface RestoreOutcome {
  count: number;
  error: unknown;
}

const tryRestore = async (
  items: TrashItem[],
  restore: (ids: string[]) => Promise<number>,
): Promise<RestoreOutcome> => {
  if (items.length === 0) return { count: 0, error: null };

  try {
    return { count: await restore(items.map((item) => item.id)), error: null };
  } catch (error) {
    logger.error("Restoring from the trash failed", error);

    return { count: 0, error };
  }
};

// A new tab, so the explorer tabs already open stay where the user left them.
const openFolder = (directoryId: string | null) => {
  tabStore.createTab(directoryId);
  void router.push({ name: "dashboard" });
};

const announceRestored = (restored: TrashItem[]) => {
  const title = `Restored ${describeTrashItems(restored)}`;
  const options: AppToastOptions = { description: describeWhereRestored(restored) };
  const destination = folderToOpen(restored);

  if (destination) {
    options.actions = [
      {
        icon: "i-lucide-folder-open",
        label: "Open folder",
        onClick: () => {
          openFolder(destination.directoryId);
        },
      },
    ];
  }

  if (restored.some((item) => hidingFolder(item, restored) !== null)) {
    toast.warning(title, options);
    return;
  }

  toast.success(title, options);
};

// The server says how many came back but not which, so a partial result can't name them.
const announceShortfall = (items: TrashItem[], { count, error }: RestoreOutcome) => {
  if (count >= items.length) return;

  if (count > 0) {
    toast.warning(`Restored ${count} of ${describeTrashItems(items)}`, SOME_NOT_RESTORED);
    return;
  }

  toast.error(`Couldn't restore ${describeTrashItems(items)}`, error ?? NOTHING_RESTORED);
};

const restoreSelected = async () => {
  const items = selection.items.value;
  const folders = items.filter((item) => item.isDirectory);
  const files = items.filter((item) => !item.isDirectory);

  isRestoring.value = true;

  // One after the other, because a chosen file can sit inside a chosen folder.
  const folderOutcome = await tryRestore(folders, restoreDirectoriesAsync);
  const fileOutcome = await tryRestore(files, restoreFilesAsync);

  const restoredFolders = folderOutcome.count >= folders.length ? folders : [];
  // A folder may have brought the file back already, so the server had nothing left to count.
  const broughtAlong = files.filter((file) => isInsideAny(file, restoredFolders));
  const otherFiles = files.filter((file) => !broughtAlong.includes(file));
  const restoredFiles = fileOutcome.count >= otherFiles.length ? files : broughtAlong;
  const restored = [...restoredFolders, ...restoredFiles];

  selection.clear();
  await list.refresh();
  isRestoring.value = false;

  if (restored.length > 0) announceRestored(restored);

  announceShortfall(folders, folderOutcome);
  announceShortfall(otherFiles, fileOutcome);
};

// Choosing Trash in the sidebar afterwards shows everything again.
watch(nameFromAddress, (name) => {
  searchQuery.value = name;
});

watchDebounced(
  searchQuery,
  (value) => {
    debouncedSearch.value = value;
  },
  { debounce: 300 },
);

watch([debouncedSearch, daysFilter], () => {
  currentPage.value = 1;
});

watch(isPastTheEnd, (isPast) => {
  if (isPast) currentPage.value = Math.max(1, pageCount.value);
});

// Selection is page-scoped: a restore must never reach rows the user can no longer see.
watch([currentPage, debouncedSearch, daysFilter], selection.clear);
</script>
