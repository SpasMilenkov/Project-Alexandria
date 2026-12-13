namespace Alexandria.Infrastructure.Backups;

/// <summary>One row of <c>pg_stat_archiver</c> with the archiving setting beside it.</summary>
public sealed class DatabaseArchivingRow
{
    public string ArchiveMode { get; init; } = "off";

    public DateTime? LastArchivedTime { get; init; }

    public DateTime? LastFailedTime { get; init; }
}
