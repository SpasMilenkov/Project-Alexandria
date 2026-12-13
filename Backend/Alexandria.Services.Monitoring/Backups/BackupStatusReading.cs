namespace Alexandria.Services.Monitoring.Backups;

/// <summary>What reading the Builder's status file gave.</summary>
public sealed record BackupStatusReading
{
    /// <summary>False when this server was not told where the file is.</summary>
    public required bool Configured { get; init; }

    /// <summary>The file is there but could not be read, which is never reported as fine.</summary>
    public bool Unreadable { get; init; }

    public BackupStatusReport? Report { get; init; }
}
