import { describe, expect, it } from "vitest";

import type { BackupStatus } from "@/api/backups";

import { BackupHealth, BackupRunOutcome } from "@/enums";
import { backupDetails, backupHealthDisplay } from "@/features/backups/status";

const NOW = Date.parse("2026-12-11T12:00:00Z");

const status = (overrides: Partial<BackupStatus> = {}): BackupStatus => ({
  archiving: true,
  archivingFailedAt: null,
  changesDroppedAt: null,
  health: BackupHealth.Healthy,
  lastArchivedAt: "2026-12-11T11:59:00Z",
  lastGoodBackupAt: "2026-12-11T03:10:00Z",
  lastRunAt: "2026-12-11T03:00:00Z",
  lastRunOutcome: BackupRunOutcome.Succeeded,
  lastTestRestoreAt: null,
  localEncrypted: true,
  nextBackupAt: "2026-12-12T03:00:00Z",
  reportConfigured: true,
  reportedAt: "2026-12-11T03:12:00Z",
  s3Copy: false,
  scheduledTime: "03:00",
  testRestoreFailedAt: null,
  ...overrides,
});

describe("backupHealthDisplay", () => {
  it.each([
    [BackupHealth.NotSetUp, "neutral", "Not set up"],
    [BackupHealth.Healthy, "success", "Healthy"],
    [BackupHealth.NotScheduled, "warning", "Not scheduled"],
    [BackupHealth.Overdue, "warning", "Overdue"],
    [BackupHealth.LastBackupFailed, "error", "Failed"],
    [BackupHealth.ChangesNotArchived, "error", "Not archiving"],
    [BackupHealth.RecoveryGap, "warning", "Gap"],
    [BackupHealth.Unknown, "warning", "Unknown"],
    [BackupHealth.TestRestoreFailed, "error", "Test failed"],
  ])("gives health %s its badge", (health, color, label) => {
    const display = backupHealthDisplay(
      status({ changesDroppedAt: "2026-12-11T05:00:00Z", health }),
      NOW,
    );

    expect(display.color).toBe(color);
    expect(display.label).toBe(label);
    expect(display.title.length).toBeGreaterThan(0);
  });

  it("tells how to turn backups on when they are not set up", () => {
    expect(
      backupHealthDisplay(status({ health: BackupHealth.NotSetUp }), NOW).description,
    ).toContain("Set up regular backups");
  });

  it("names the copy that was still saved when only one failed", () => {
    const display = backupHealthDisplay(
      status({
        health: BackupHealth.LastBackupFailed,
        lastRunOutcome: BackupRunOutcome.BucketFailed,
      }),
      NOW,
    );

    expect(display.title).toBe("The S3 bucket missed the last backup");
    expect(display.description).toContain("backup folder's copy was saved");
  });

  it("says when changes started failing to reach the backups", () => {
    const display = backupHealthDisplay(
      status({
        archivingFailedAt: "2026-12-11T09:00:00Z",
        health: BackupHealth.ChangesNotArchived,
      }),
      NOW,
    );

    expect(display.description).toContain("Failing since 3 hours ago");
  });

  it("says a copy has no backup yet instead of naming a schedule still ahead", () => {
    const display = backupHealthDisplay(
      status({ health: BackupHealth.Overdue, lastGoodBackupAt: null }),
      NOW,
    );

    expect(display.description).toContain("has no backup yet");
  });

  it("says when a missed backup was due", () => {
    const display = backupHealthDisplay(
      status({ health: BackupHealth.Overdue, nextBackupAt: "2026-12-11T03:00:00Z" }),
      NOW,
    );

    expect(display.description).toContain("It was due 9 hours ago");
  });

  it("points at the missing server setting when the report is not configured", () => {
    const display = backupHealthDisplay(
      status({ health: BackupHealth.Unknown, reportConfigured: false, reportedAt: null }),
      NOW,
    );

    expect(display.description).toContain("Backups__StatusFile");
  });
});

describe("backupDetails", () => {
  it("lists nothing before backups are set up", () => {
    expect(backupDetails(status({ health: BackupHealth.NotSetUp }), NOW)).toEqual([]);
  });

  it("describes the schedule, the copies and the changes", () => {
    const details = Object.fromEntries(
      backupDetails(status({ s3Copy: true }), NOW).map((detail) => [detail.label, detail.value]),
    );

    expect(details["Last good backup"]).toBe("9 hours ago");
    expect(details["Next backup"]).toBe("Daily at 03:00, in 15 hours");
    expect(details.Copies).toBe("Folder, encrypted; S3 bucket, encrypted");
    expect(details.Changes).toBe("Last sent 1 minute ago");
    expect(details["Last test restore"]).toBe("None yet");
  });

  it("shows a failed test restore over an older one that passed", () => {
    const details = Object.fromEntries(
      backupDetails(
        status({
          health: BackupHealth.TestRestoreFailed,
          lastTestRestoreAt: "2026-11-27T03:20:00Z",
          testRestoreFailedAt: "2026-12-11T03:20:00Z",
        }),
        NOW,
      ).map((detail) => [detail.label, detail.value]),
    );

    expect(details["Last test restore"]).toBe("Failed 9 hours ago");
  });

  it("shows a missing schedule and an unknown report plainly", () => {
    const details = Object.fromEntries(
      backupDetails(
        status({ health: BackupHealth.Unknown, nextBackupAt: null, reportedAt: null }),
        NOW,
      ).map((detail) => [detail.label, detail.value]),
    );

    expect(details["Next backup"]).toBe("Not scheduled");
    expect(details.Copies).toBe("Unknown");
  });
});
