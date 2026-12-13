using Alexandria.Dto.Backups;

namespace Alexandria.Common.Services;

public interface IBackupStatusService
{
    /// <summary>
    /// The Builder's latest report on the database backups, judged against the database's live
    /// archiving and the clock.
    /// </summary>
    Task<BackupStatusDto> GetAsync(CancellationToken ct);
}
