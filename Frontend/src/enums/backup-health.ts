// Mirrors backend BackupHealth ordinals (Alexandria.Dto.Backups.BackupHealth).
export enum BackupHealth {
  NotSetUp = 0,
  Healthy = 1,
  NotScheduled = 2,
  Overdue = 3,
  LastBackupFailed = 4,
  ChangesNotArchived = 5,
  RecoveryGap = 6,
  Unknown = 7,
  TestRestoreFailed = 8,
}
