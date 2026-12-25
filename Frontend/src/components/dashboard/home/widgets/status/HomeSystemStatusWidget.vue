<script setup lang="ts">
import { useElementSize } from "@vueuse/core";
import { computed, ref } from "vue";

import type { HomeWidget } from "@/types/home";

import { isAuthError } from "@/api/shuffle";
import HomeWidgetDataState from "@/components/dashboard/home/grid/HomeWidgetDataState.vue";
import { useHomeWidgetQuery } from "@/composables/useHomeWidgetPreview";
import { useLiveRefresh } from "@/composables/useLiveRefresh";
import { useMinuteNow } from "@/composables/useMinuteNow";
import { HomeStatusStyle } from "@/enums/home-widget";
import {
  HOME_STATUS_COLUMN_GAP,
  HOME_STATUS_PRESENTATION,
  homeCurrentStatusRows,
  homeHistoryRows,
  homeOverallStatus,
  homeStatusGrid,
  homeTroubleFirst,
} from "@/features/home/widgets/status-activity";
import { homeSystemStatus } from "@/queries/home-status-activity";
import { useHomeStore } from "@/stores/home";

const { widget } = defineProps<{ widget: HomeWidget }>();

const store = useHomeStore();
const now = useMinuteNow();
const list = ref<HTMLElement | null>(null);
const isHistory = computed(() => widget.options.statusStyle === HomeStatusStyle.History);
const isBeacon = computed(() => widget.options.statusStyle === HomeStatusStyle.Beacon);
const verdictOnly = computed(() => isBeacon.value && widget.width <= 4 && widget.height <= 2);

const query = useHomeWidgetQuery(
  () =>
    homeSystemStatus({
      userId: store.ownerId ?? "",
      epoch: store.ownerEpoch,
      history: isHistory.value,
    }),
  (preview) => {
    const session = {
      userId: store.ownerId ?? "",
      epoch: store.ownerEpoch,
      history: isHistory.value,
    };

    if (isHistory.value) return { ...session, current: null, historyDays: preview.statusHistory };

    return { ...session, current: preview.currentStatus, historyDays: null };
  },
);

const response = computed(() => {
  const data = query.data.value;
  if (
    data?.userId !== store.ownerId ||
    data.epoch !== store.ownerEpoch ||
    data.history !== isHistory.value ||
    query.error.value
  )
    return null;

  return data;
});

const currentRows = computed(() =>
  homeTroubleFirst(homeCurrentStatusRows(response.value?.current ?? []), (row) => row.state),
);
const historyRows = computed(() =>
  homeTroubleFirst(
    homeHistoryRows(response.value?.historyDays ?? [], now.value),
    (row) => row.days.at(-1)?.state ?? "Unknown",
  ),
);
const affected = computed(() =>
  currentRows.value.filter((row) => row.state === "Down" || row.state === "Degraded"),
);
const summary = computed(() => {
  if (!affected.value.length) return `${currentRows.value.length} services`;
  if (isBeacon.value) return affected.value.map((row) => row.label).join(", ");

  return `${affected.value.length} of ${currentRows.value.length} affected`;
});
const verdict = computed(
  () => HOME_STATUS_PRESENTATION[homeOverallStatus(currentRows.value.map((row) => row.state))],
);
const authPending = computed(() => isAuthError(query.error.value));
const empty = computed(() => {
  if (!response.value) return false;
  if (isHistory.value) return !response.value.historyDays?.length;

  return !response.value.current?.length;
});

const { width, height } = useElementSize(list);
const inlineHistory = computed(() => width.value >= 300);
const rowSize = computed(() => {
  if (!isHistory.value) return { minWidth: 170, minHeight: 26, most: "2.5rem" };
  if (inlineHistory.value) return { minWidth: 300, minHeight: 24, most: "2.25rem" };

  return { minWidth: 150, minHeight: 38, most: "3.25rem" };
});
const grid = computed(() =>
  homeStatusGrid(
    { width: width.value, height: height.value },
    { count: currentRows.value.length, ...rowSize.value },
  ),
);
const shown = computed(() => grid.value.columns * grid.value.rows);
// Below this the state's name would cut into the service's name.
const namesState = computed(() => grid.value.columnWidth >= 220);
const gridStyle = computed(() => ({
  gridTemplateColumns: `repeat(${grid.value.columns}, minmax(0, 1fr))`,
  gridTemplateRows: `repeat(${grid.value.rows}, minmax(0, ${rowSize.value.most}))`,
  columnGap: `${HOME_STATUS_COLUMN_GAP}px`,
}));

useLiveRefresh(() => {
  if (store.ownerId && !store.isEditing) void query.refresh();
}, 60_000);
</script>

<template>
  <div
    class="status-widget flex min-h-0 flex-1 flex-col gap-2"
    :class="{
      'pointer-events-none': store.isEditing,
      'status-verdict-only': verdictOnly,
      'status-stacked': isBeacon && widget.width <= 2,
      'status-beacon-list': isBeacon && !verdictOnly,
    }"
  >
    <p
      v-if="query.error.value && !authPending"
      class="text-sm font-medium text-gray-900 dark:text-gray-100"
    >
      Status unknown
    </p>

    <HomeWidgetDataState
      :loading="authPending || (!response && !query.error.value)"
      :failed="!response && Boolean(query.error.value)"
      @retry="query.refresh()"
    >
      <div
        v-if="empty"
        class="flex min-h-0 flex-1 flex-col items-center justify-center gap-2 text-center"
      >
        <UIcon name="i-lucide-circle" class="size-8 text-gray-500 dark:text-gray-500" />
        <p class="text-sm font-medium text-gray-900 dark:text-gray-100">No status data</p>
        <p class="status-empty-description text-xs text-gray-600 dark:text-gray-400">
          Service information is not available yet.
        </p>
      </div>

      <template v-else-if="response">
        <div v-if="isBeacon" class="status-verdict flex shrink-0 items-center gap-3">
          <span
            class="status-symbol flex shrink-0 items-center justify-center rounded-full"
            :class="[verdict.wash, verdict.text]"
          >
            <UIcon :name="verdict.icon" class="size-3/5" />
          </span>

          <div class="min-w-0">
            <p class="status-verdict-label font-semibold text-gray-900 dark:text-gray-100">
              {{ verdict.verdict }}
            </p>
            <p
              class="status-summary mt-1 line-clamp-2 text-xs text-gray-600 dark:text-gray-400"
              :title="summary"
            >
              {{ summary }}
            </p>
          </div>
        </div>

        <div v-else-if="!isHistory" class="flex shrink-0 items-center gap-2">
          <UIcon :name="verdict.icon" class="size-4 shrink-0" :class="verdict.text" />
          <p
            class="min-w-0 flex-1 truncate text-sm font-semibold text-gray-900 dark:text-gray-100"
            :title="verdict.verdict"
          >
            {{ verdict.verdict }}
          </p>
          <p class="status-count shrink-0 text-xs text-gray-600 dark:text-gray-400">
            {{ summary }}
          </p>
        </div>

        <p v-else class="shrink-0 text-xs text-gray-600 dark:text-gray-400">Last 30 days · UTC</p>

        <div
          v-if="!verdictOnly"
          ref="list"
          class="status-service-list grid min-h-0 flex-1 grid-flow-col content-start overflow-hidden"
          :style="gridStyle"
        >
          <template v-if="isHistory">
            <div
              v-for="row in historyRows.slice(0, shown)"
              :key="row.service"
              class="flex min-w-0"
              :class="inlineHistory ? 'items-center gap-3' : 'flex-col justify-center gap-1'"
            >
              <p
                class="truncate text-xs font-medium text-gray-900 dark:text-gray-100"
                :class="{ 'w-30 shrink-0': inlineHistory }"
                :title="row.label"
              >
                {{ row.label }}
              </p>

              <div
                class="flex min-w-0"
                :class="inlineHistory ? 'flex-1 gap-0.5' : 'gap-px'"
                :aria-label="`${row.label}: daily recorded status, oldest to newest`"
              >
                <span
                  v-for="day in row.days"
                  :key="day.date"
                  class="status-day h-3.5 min-w-0 flex-1"
                  :class="HOME_STATUS_PRESENTATION[day.state].fill"
                  :title="`${day.date}: ${HOME_STATUS_PRESENTATION[day.state].label}`"
                  :aria-label="`${day.date}: ${HOME_STATUS_PRESENTATION[day.state].label}`"
                  role="img"
                />
              </div>
            </div>
          </template>

          <template v-else>
            <div
              v-for="(row, index) in currentRows.slice(0, shown)"
              :key="row.service"
              class="flex min-w-0 items-center gap-2"
              :class="{
                'border-t border-gray-200/70 dark:border-gray-700/70': index % grid.rows !== 0,
              }"
            >
              <span class="flex size-4 shrink-0 items-center justify-center">
                <span
                  v-if="row.state === 'Healthy'"
                  class="size-2 rounded-full"
                  :class="HOME_STATUS_PRESENTATION[row.state].fill"
                />
                <UIcon
                  v-else
                  :name="HOME_STATUS_PRESENTATION[row.state].icon"
                  class="size-4"
                  :class="HOME_STATUS_PRESENTATION[row.state].text"
                />
              </span>
              <span
                class="min-w-0 flex-1 truncate text-xs text-gray-900 dark:text-gray-100"
                :title="row.label"
                >{{ row.label }}</span
              >
              <span
                class="shrink-0 text-xs"
                :class="[HOME_STATUS_PRESENTATION[row.state].text, { 'sr-only': !namesState }]"
                >{{ HOME_STATUS_PRESENTATION[row.state].label }}</span
              >
            </div>
          </template>
        </div>

        <RouterLink
          v-if="!verdictOnly"
          to="/status"
          :tabindex="store.isEditing ? -1 : undefined"
          class="status-link self-start text-xs text-gray-600 underline-offset-4 hover:underline focus-visible:outline-2 focus-visible:outline-primary dark:text-gray-400"
          >View status page</RouterLink
        >
      </template>
    </HomeWidgetDataState>
  </div>
</template>

<style scoped>
.status-verdict-label {
  font-size: clamp(0.875rem, 6cqi, 1.25rem);
  line-height: 1.25;
  text-wrap: balance;
}

.status-symbol {
  width: 3rem;
  height: 3rem;
}

/* A mark in a chart: the user's corner radius would turn these narrow bars into beads. */
.status-day {
  border-radius: 2px;
}

.status-link {
  display: none;
}

.status-stacked .status-verdict {
  flex-direction: column;
  align-items: flex-start;
  gap: 0.5rem;
}

.status-verdict-only {
  container-type: size;
}

.status-verdict-only .status-verdict {
  flex: 1;
}

.status-verdict-only.status-stacked .status-verdict {
  align-items: center;
  justify-content: center;
  text-align: center;
}

.status-verdict-only .status-symbol {
  width: min(3.5rem, 100cqh - 2.75rem);
  height: min(3.5rem, 100cqh - 2.75rem);
}

.status-verdict-only.status-stacked .status-summary {
  display: none;
}

@container home-widget (min-height: 240px) {
  .status-link {
    display: block;
  }
}

@container home-widget (max-height: 200px) {
  .status-empty-description {
    display: none;
  }
}

@container home-widget (max-width: 240px) {
  .status-count {
    display: none;
  }
}

@container home-widget (min-width: 420px) and (max-height: 200px) {
  .status-beacon-list {
    flex-direction: row;
    align-items: center;
    gap: 1.5rem;
  }

  .status-beacon-list .status-verdict {
    flex: 0 1 38%;
  }

  .status-beacon-list .status-service-list {
    align-self: stretch;
    align-content: center;
  }
}
</style>
