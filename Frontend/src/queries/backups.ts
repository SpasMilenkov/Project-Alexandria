import { defineQueryOptions } from "@pinia/colada";

import { backupsApi } from "@/api/backups";

export const BACKUP_QUERY_KEYS = {
  root: ["admin", "backups"] as const,
  status: () => [...BACKUP_QUERY_KEYS.root, "status"],
};

export const backupStatus = defineQueryOptions(() => ({
  key: BACKUP_QUERY_KEYS.status(),
  placeholderData: (prev) => prev,
  query: () => backupsApi.getStatus(),
  staleTime: 60_000,
}));
