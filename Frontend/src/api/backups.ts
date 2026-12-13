import type { BackupHealth, BackupRunOutcome } from "@/enums";

import { api } from "./client";

export interface BackupStatus {
  health: BackupHealth;
  reportConfigured: boolean;
  reportedAt: string | null;
  lastGoodBackupAt: string | null;
  nextBackupAt: string | null;
  scheduledTime: string | null;
  lastRunAt: string | null;
  lastRunOutcome: BackupRunOutcome | null;
  lastTestRestoreAt: string | null;
  testRestoreFailedAt: string | null;
  localEncrypted: boolean | null;
  s3Copy: boolean | null;
  archiving: boolean;
  lastArchivedAt: string | null;
  archivingFailedAt: string | null;
  changesDroppedAt: string | null;
}

export const backupsApi = {
  getStatus: (): Promise<BackupStatus> => api.get<BackupStatus>("/admin/backups"),
};
