using Alexandria.Common.Backups;
using Alexandria.Common.Services;
using Alexandria.Data.Context;
using Microsoft.EntityFrameworkCore;

namespace Alexandria.Infrastructure.Backups;

/// <summary>
/// Asked live rather than through the Builder's report, because archiving breaks between backups,
/// for example when the stack is started from a Compose file without the backup container.
/// </summary>
public sealed class DatabaseArchivingProbe(AlexandriaDbContext context) : IDatabaseArchivingProbe
{
    public async Task<DatabaseArchiving> ReadAsync(CancellationToken ct)
    {
        var row = await context.Database.SqlQuery<DatabaseArchivingRow>($"""
            SELECT current_setting('archive_mode') AS "ArchiveMode",
                   last_archived_time AS "LastArchivedTime",
                   last_failed_time AS "LastFailedTime"
            FROM pg_stat_archiver
            """).SingleAsync(ct);

        return new DatabaseArchiving
        {
            Enabled = row.ArchiveMode != "off",
            LastArchivedAt = Utc(row.LastArchivedTime),
            LastFailedAt = Utc(row.LastFailedTime),
        };
    }

    private static DateTimeOffset? Utc(DateTime? value) =>
        value is { } time ? new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Utc)) : null;
}
