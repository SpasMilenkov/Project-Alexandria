<template>
  <section
    class="flex flex-col gap-4 rounded-[14px] border border-gray-200/70 p-4 frosted-glass glass-surface sm:p-5 dark:border-gray-700/70"
    aria-labelledby="backup-status-title"
  >
    <div class="flex items-start gap-3">
      <span
        class="grid h-10 w-10 shrink-0 place-items-center rounded-lg border border-gray-200/70 text-gray-600 dark:border-gray-700/70 dark:text-gray-400"
      >
        <UIcon name="i-lucide-database-backup" class="h-5 w-5" />
      </span>

      <div class="min-w-0 flex-1">
        <div class="flex items-center gap-1.5">
          <h3
            id="backup-status-title"
            class="text-base font-semibold text-gray-900 dark:text-gray-100"
          >
            Database backups
          </h3>
          <InfoHint
            v-if="display"
            title="Database backups"
            icon="i-lucide-database-backup"
            :guidance="isHealthy ? BACKUP_FILES_NOTE : undefined"
            data-backup-hint
          >
            {{ isHealthy ? display.description : BACKUP_FILES_NOTE }}
          </InfoHint>
        </div>
        <p v-if="display" class="mt-0.5 text-sm text-gray-600 dark:text-gray-400" data-backup-title>
          {{ display.title }}
        </p>
      </div>

      <UBadge v-if="display" :color="display.color" variant="subtle" size="sm" data-backup-badge>
        {{ display.label }}
      </UBadge>
    </div>

    <div v-if="isPending" class="flex items-center justify-center py-8">
      <BlockSpinner :size="24" aria-label="Loading backup status" class="text-gray-500" />
    </div>

    <UAlert
      v-else-if="error && !data"
      color="error"
      variant="subtle"
      icon="i-lucide-circle-alert"
      title="Couldn't load the backup status"
      :description="error.message"
    />

    <template v-else-if="data && display">
      <!-- Only a state that needs action keeps its text on the card; a healthy one says it in
           the hint. -->
      <p v-if="!isHealthy" class="text-sm text-gray-700 dark:text-gray-300" data-backup-description>
        {{ display.description }}
      </p>

      <dl
        v-if="details.length > 0"
        class="grid grid-cols-1 gap-x-6 gap-y-3 sm:grid-cols-2 xl:grid-cols-3 2xl:grid-cols-5"
      >
        <div v-for="detail in details" :key="detail.label" data-backup-detail>
          <dt class="text-xs text-gray-500 dark:text-gray-500">{{ detail.label }}</dt>
          <dd
            class="mt-0.5 text-sm text-gray-900 dark:text-gray-100"
            :title="detail.exact ? formatDateTime(detail.exact) : undefined"
          >
            {{ detail.value }}
          </dd>
        </div>
      </dl>
    </template>
  </section>
</template>

<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { computed } from "vue";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import InfoHint from "@/components/common/InfoHint.vue";
import { useLiveRefresh } from "@/composables/useLiveRefresh";
import { BackupHealth } from "@/enums";
import { BACKUP_FILES_NOTE, backupDetails, backupHealthDisplay } from "@/features/backups/status";
import { backupStatus } from "@/queries/backups";
import { formatDateTime } from "@/utils/date-formatters";

const { data, error, isPending, refetch } = useQuery(backupStatus());

// Archiving can stop between backups, and the server reads it live.
useLiveRefresh(refetch, 60_000);

const display = computed(() => (data.value ? backupHealthDisplay(data.value) : null));
const details = computed(() => (data.value ? backupDetails(data.value) : []));
const isHealthy = computed(() => data.value?.health === BackupHealth.Healthy);
</script>
