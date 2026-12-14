<template>
  <span v-if="label" class="flex min-w-0 items-baseline gap-2" :title="ipAddress">
    <span class="shrink-0 text-sm text-gray-900 dark:text-gray-100">{{ label }}</span>
    <span class="truncate font-mono text-xs text-gray-600 dark:text-gray-400">
      {{ ipAddress }}
    </span>
  </span>

  <span v-else class="truncate font-mono text-sm text-gray-900 dark:text-gray-100">
    {{ ipAddress }}
  </span>
</template>

<script setup lang="ts">
import { computed } from "vue";

import { networkLabel } from "@/features/audit/access";

const { ipAddress } = defineProps<{
  ipAddress: string;
}>();

// The address stays beside the name, so two machines on the same LAN still tell apart.
const label = computed(() => networkLabel(ipAddress));
</script>
