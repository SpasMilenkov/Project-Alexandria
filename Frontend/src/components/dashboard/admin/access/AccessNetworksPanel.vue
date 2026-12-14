<script setup lang="ts">
import { computed } from "vue";

import type { AccessNetwork } from "@/api/adminAudit";

import InfoHint from "@/components/common/InfoHint.vue";
import NetworkAddress from "@/components/dashboard/admin/access/NetworkAddress.vue";
import IntegrationPanel from "@/components/dashboard/integrations/IntegrationPanel.vue";
import { AuditEventCode } from "@/enums/audit-event-code";
import {
  LOCAL_NETWORK_LABEL,
  LOOPBACK_LABEL,
  WIDEST_ACCESS_WINDOW,
  isWithinDays,
} from "@/features/audit/access";
import { toAuditRouteQuery } from "@/features/audit/query";
import { formatCount } from "@/utils/count";
import { formatCalendarDate, formatDateTime, formatTimeAgo } from "@/utils/date-formatters";

const {
  networks,
  windowDays,
  expanded = false,
} = defineProps<{
  networks: AccessNetwork[];
  windowDays: number;
  // Expanded, the panel takes the page's main column and lists every address.
  expanded?: boolean;
}>();

const emit = defineEmits<{ widen: []; toggle: [] }>();

// The side column only has room for the latest few; the rest are one arrow away.
const PREVIEW_SIZE = 5;

// One template for both layouts: in a narrow panel each cell carries its own label, in a
// wide one the header row does.
const GRID = "@2xl:grid-cols-[minmax(0,1.5fr)_5rem_5rem_minmax(0,1fr)_6rem]";

const canWiden = computed(() => windowDays < WIDEST_ACCESS_WINDOW);

const hint = computed(() => `Addresses signed in from in the last ${windowDays} days`);

const preview = computed(() => networks.slice(0, PREVIEW_SIZE));

const toggleLabel = computed(() => {
  if (expanded) return "Back to accounts";

  return `Show all ${networks.length} in the main panel`;
});

const toggleIcon = computed(() => {
  if (expanded) return "i-lucide-arrow-left";

  return "i-lucide-arrow-right";
});

const networkLink = (network: AccessNetwork) => ({
  name: "admin-activity-log",
  query: toAuditRouteQuery({ events: [AuditEventCode.UserLogin], ip: network.ipAddress }),
});

const networkCaption = (network: AccessNetwork) =>
  `${formatCount(network.signIns, "sign-in")} · ${formatCount(network.accountCount, "account")}`;

const isNew = (network: AccessNetwork) => isWithinDays(network.firstSeen, windowDays);
</script>

<template>
  <IntegrationPanel title="Networks" :flush="expanded || networks.length === 0">
    <template #actions>
      <InfoHint
        title="Networks"
        icon="i-lucide-map-pin"
        guidance="An address you don't recognize is worth a look: select it for its sign-ins in the log."
        class="-ml-1.5"
      >
        {{ hint }}, newest first. New marks an address first used in this window. Addresses inside
        your home network show as {{ LOCAL_NETWORK_LABEL }}, and the server's own as
        {{ LOOPBACK_LABEL }}.
      </InfoHint>

      <UTooltip v-if="expanded || networks.length > 0" :text="toggleLabel" :delay-duration="200">
        <UButton
          :icon="toggleIcon"
          :aria-label="toggleLabel"
          size="xs"
          color="neutral"
          variant="ghost"
          class="ml-auto"
          @click="emit('toggle')"
        />
      </UTooltip>
    </template>

    <!-- Sits in a narrow side column, so an empty window gets one line, not a tall panel. -->
    <div v-if="networks.length === 0" class="flex flex-col items-start gap-3 px-4 py-3 sm:px-5">
      <p class="flex items-center gap-2 text-sm text-gray-600 dark:text-gray-400">
        <UIcon name="i-lucide-map-pin" class="h-4 w-4 shrink-0 text-gray-500" />
        Nobody signed in during this window
      </p>

      <UButton v-if="canWiden" size="xs" color="neutral" variant="outline" @click="emit('widen')">
        Look back {{ WIDEST_ACCESS_WINDOW }} days
      </UButton>
    </div>

    <!-- A column, so a page that gives the panel a fixed height hands it to the rows, which
         then scroll under the header row. -->
    <div v-else-if="expanded" class="@container flex h-full flex-col">
      <div
        class="hidden shrink-0 gap-4 border-b border-gray-200/70 px-5 py-2 text-xs font-medium text-gray-600 @2xl:grid dark:border-gray-700/70 dark:text-gray-400"
        :class="GRID"
        aria-hidden="true"
      >
        <span>Address</span>
        <span class="text-right">Sign-ins</span>
        <span class="text-right">Accounts</span>
        <span>First seen</span>
        <span class="text-right">Last seen</span>
      </div>

      <ul
        class="min-h-0 flex-1 divide-y divide-gray-200/70 overflow-y-auto dark:divide-gray-700/70"
      >
        <li v-for="network in networks" :key="network.ipAddress">
          <RouterLink
            :to="networkLink(network)"
            class="grid grid-cols-2 gap-x-4 gap-y-2 px-4 py-3 transition-colors hover:bg-gray-500/5 focus-visible:bg-gray-500/10 focus-visible:outline-none sm:px-5 @2xl:items-center dark:hover:bg-gray-400/5"
            :class="GRID"
          >
            <div class="col-span-2 flex min-w-0 items-center gap-2.5 @2xl:col-span-1">
              <UIcon
                name="i-lucide-map-pin"
                class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400"
              />
              <NetworkAddress :ip-address="network.ipAddress" />
              <UBadge
                v-if="isNew(network)"
                color="info"
                variant="subtle"
                size="sm"
                class="shrink-0"
              >
                New
              </UBadge>
            </div>

            <div class="flex flex-col @2xl:block @2xl:text-right">
              <span class="text-xs text-gray-600 @2xl:hidden dark:text-gray-400">Sign-ins</span>
              <span class="text-sm text-gray-900 tabular-nums dark:text-gray-100">
                {{ network.signIns }}
              </span>
            </div>

            <div class="flex flex-col @2xl:block @2xl:text-right">
              <span class="text-xs text-gray-600 @2xl:hidden dark:text-gray-400">Accounts</span>
              <span class="text-sm text-gray-900 tabular-nums dark:text-gray-100">
                {{ network.accountCount }}
              </span>
            </div>

            <div class="flex flex-col @2xl:block">
              <span class="text-xs text-gray-600 @2xl:hidden dark:text-gray-400">First seen</span>
              <span class="text-sm text-gray-900 dark:text-gray-100">
                {{ formatCalendarDate(network.firstSeen) }}
              </span>
            </div>

            <div class="flex flex-col @2xl:block @2xl:text-right">
              <span class="text-xs text-gray-600 @2xl:hidden dark:text-gray-400">Last seen</span>
              <time
                :datetime="network.lastSeen"
                :title="formatDateTime(network.lastSeen)"
                class="text-sm text-gray-900 dark:text-gray-100"
              >
                {{ formatTimeAgo(network.lastSeen, { style: "narrow" }) }}
              </time>
            </div>
          </RouterLink>
        </li>
      </ul>
    </div>

    <ul v-else class="-mx-2 flex flex-col">
      <li v-for="network in preview" :key="network.ipAddress">
        <RouterLink
          :to="networkLink(network)"
          class="flex items-center gap-3 rounded-lg px-2 py-1.5 transition-colors hover:bg-gray-500/5 focus-visible:bg-gray-500/10 focus-visible:outline-none dark:hover:bg-gray-400/5"
        >
          <UIcon
            name="i-lucide-map-pin"
            class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400"
          />

          <div class="min-w-0 flex-1">
            <p class="flex items-center gap-2">
              <NetworkAddress :ip-address="network.ipAddress" />
              <UBadge
                v-if="isNew(network)"
                color="info"
                variant="subtle"
                size="sm"
                class="shrink-0"
              >
                New
              </UBadge>
            </p>
            <p class="truncate text-xs text-gray-600 dark:text-gray-400">
              {{ networkCaption(network) }} · first seen
              {{ formatCalendarDate(network.firstSeen) }}
            </p>
          </div>

          <time
            :datetime="network.lastSeen"
            :title="formatDateTime(network.lastSeen)"
            class="shrink-0 text-xs text-gray-600 dark:text-gray-400"
          >
            {{ formatTimeAgo(network.lastSeen, { style: "narrow" }) }}
          </time>
        </RouterLink>
      </li>
    </ul>
  </IntegrationPanel>
</template>
