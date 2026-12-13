import type { BackupStatus } from "@/api/backups";

import { BackupHealth, BackupRunOutcome } from "@/enums";
import { formatTimeAgo } from "@/utils/date-formatters";

export type BackupBadgeColor = "success" | "warning" | "error" | "neutral";

export interface BackupHealthDisplay {
  label: string;
  color: BackupBadgeColor;
  title: string;
  description: string;
}

export interface BackupDetail {
  label: string;
  value: string;
  /** The exact moment behind a relative value, for a tooltip. */
  exact?: string;
}

// Backups run on the server's own account, so the log is read there.
export const BACKUP_LOG_COMMAND = "journalctl --user --unit 'alexandria-backup-*'";

const AGO = { absoluteAfterDays: 7, rounding: "nearest" } as const;

const ago = (value: string, now: number) => formatTimeAgo(value, { ...AGO, now });

const failedRunTitles: Record<BackupRunOutcome, string> = {
  [BackupRunOutcome.Succeeded]: "The last backup failed",
  [BackupRunOutcome.Failed]: "The last backup failed",
  [BackupRunOutcome.StackStopped]: "The last backup found Alexandria's database stopped",
  [BackupRunOutcome.FolderFailed]: "The backup folder missed the last backup",
  [BackupRunOutcome.BucketFailed]: "The S3 bucket missed the last backup",
};

const failedRunDescription = (status: BackupStatus, now: number): string => {
  const when = status.lastRunAt ? `Tried ${ago(status.lastRunAt, now)}. ` : "";

  if (status.lastRunOutcome === BackupRunOutcome.FolderFailed)
    return `${when}The S3 copy was saved. Check that the backup folder's disk is mounted and has room, then read the log with ${BACKUP_LOG_COMMAND}.`;
  if (status.lastRunOutcome === BackupRunOutcome.BucketFailed)
    return `${when}The backup folder's copy was saved. Check that the bucket is reachable, then read the log with ${BACKUP_LOG_COMMAND}.`;
  if (status.lastRunOutcome === BackupRunOutcome.StackStopped)
    return `${when}Start the stack again; the next scheduled backup then runs as usual.`;

  return `${when}Read what happened with ${BACKUP_LOG_COMMAND} on the server.`;
};

const notArchivingDescription = (status: BackupStatus, now: number): string => {
  if (!status.archiving)
    return "The database no longer sends its changes to the backups, so nothing since the last backup can be restored. Set up regular backups again in the Builder.";

  const since = status.archivingFailedAt
    ? ` Failing since ${ago(status.archivingFailedAt, now)}.`
    : "";

  return `Nothing since the last change that went through can be restored, and the waiting changes fill the database's disk.${since} This happens when the stack was started from a Compose file without the backup container.`;
};

// The server also calls a copy without any backup overdue, and the schedule's next run says
// nothing about that copy.
const overdueDescription = (status: BackupStatus, now: number): string => {
  if (!status.lastGoodBackupAt || !status.nextBackupAt)
    return `A backup location has no backup yet. Read the log with ${BACKUP_LOG_COMMAND}.`;

  return `It was due ${ago(status.nextBackupAt, now)}. Check that the server was on, then read the log with ${BACKUP_LOG_COMMAND}.`;
};

const unknownDescription = (status: BackupStatus): string => {
  if (!status.reportConfigured)
    return "The database archives its changes, but this server was not told where the Builder reports on backups. Set Backups__StatusFile for the API.";

  return "The database archives its changes, but the Builder's report is missing or unreadable. The next backup, or a visit to the Builder's schedule screen, writes it again.";
};

/** What the card leads with: one state, the most urgent the server found. */
export const backupHealthDisplay = (
  status: BackupStatus,
  now = Date.now(),
): BackupHealthDisplay => {
  switch (status.health) {
    case BackupHealth.Healthy:
      return {
        color: "success",
        description:
          "Every change reaches the backups within an hour, and the next backup is on schedule.",
        label: "Healthy",
        title: "Backups are up to date",
      };
    case BackupHealth.NotScheduled:
      return {
        color: "warning",
        description:
          "Every change still reaches the backups. Schedule full and incremental backups in the Builder under Set up regular backups.",
        label: "Not scheduled",
        title: "Backups only run when started by hand",
      };
    case BackupHealth.Overdue:
      return {
        color: "warning",
        description: overdueDescription(status, now),
        label: "Overdue",
        title: "The scheduled backup did not run",
      };
    case BackupHealth.LastBackupFailed:
      return {
        color: "error",
        description: failedRunDescription(status, now),
        label: "Failed",
        title: failedRunTitles[status.lastRunOutcome ?? BackupRunOutcome.Failed],
      };
    case BackupHealth.ChangesNotArchived:
      return {
        color: "error",
        description: notArchivingDescription(status, now),
        label: "Not archiving",
        title: "Changes are not reaching the backups",
      };
    case BackupHealth.TestRestoreFailed:
      return {
        color: "error",
        description: `The last test restore ${ago(status.testRestoreFailedAt ?? "", now)} could not restore a backup with its later changes, or found damage in it. Backups keep running. Read what happened with ${BACKUP_LOG_COMMAND}, or run Builder --backup database --type test to try again.`,
        label: "Test failed",
        title: "The backups may not restore",
      };
    case BackupHealth.RecoveryGap:
      return {
        color: "warning",
        description: `The backups could not be reached for long, so waiting changes were dropped ${ago(status.changesDroppedAt ?? "", now)}. Restoring to a time between then and the next backup is not possible.`,
        label: "Gap",
        title: "Some changes were dropped",
      };
    case BackupHealth.Unknown:
      return {
        color: "warning",
        description: unknownDescription(status),
        label: "Unknown",
        title: "How the backups are doing is unknown",
      };
    default:
      return {
        color: "neutral",
        description:
          "Run the Builder on the server and choose Set up regular backups on its welcome screen.",
        label: "Not set up",
        title: "The database is not backed up",
      };
  }
};

const nextBackupValue = (status: BackupStatus, now: number): string => {
  if (!status.nextBackupAt) return "Not scheduled";

  const when = formatTimeAgo(status.nextBackupAt, { now, rounding: "nearest" });

  return status.scheduledTime ? `Daily at ${status.scheduledTime}, ${when}` : `Daily, ${when}`;
};

const copiesValue = (status: BackupStatus): string => {
  const folder = status.localEncrypted ? "Folder, encrypted" : "Folder, not encrypted";

  return status.s3Copy ? `${folder}; S3 bucket, encrypted` : folder;
};

const changesValue = (status: BackupStatus, now: number): string => {
  if (!status.archiving) return "Not sent";
  if (status.archivingFailedAt) return `Failing since ${ago(status.archivingFailedAt, now)}`;
  if (status.lastArchivedAt) return `Last sent ${ago(status.lastArchivedAt, now)}`;

  return "Sent as they happen";
};

const testRestoreValue = (status: BackupStatus, now: number): string => {
  if (status.testRestoreFailedAt) return `Failed ${ago(status.testRestoreFailedAt, now)}`;
  if (status.lastTestRestoreAt) return `Passed ${ago(status.lastTestRestoreAt, now)}`;

  return "None yet";
};

/** The facts under the state. Empty before backups are set up, when none of them exist. */
export const backupDetails = (status: BackupStatus, now = Date.now()): BackupDetail[] => {
  if (status.health === BackupHealth.NotSetUp) return [];

  return [
    {
      exact: status.lastGoodBackupAt ?? undefined,
      label: "Last good backup",
      value: status.lastGoodBackupAt ? ago(status.lastGoodBackupAt, now) : "None yet",
    },
    {
      exact: status.nextBackupAt ?? undefined,
      label: "Next backup",
      value: nextBackupValue(status, now),
    },
    { label: "Changes", value: changesValue(status, now) },
    { label: "Copies", value: status.reportedAt ? copiesValue(status) : "Unknown" },
    {
      exact: status.testRestoreFailedAt ?? status.lastTestRestoreAt ?? undefined,
      label: "Last test restore",
      value: testRestoreValue(status, now),
    },
  ];
};

export const BACKUP_FILES_NOTE =
  "These backups hold the database only. Uploaded files live in the file storage and need a backup of their own.";
