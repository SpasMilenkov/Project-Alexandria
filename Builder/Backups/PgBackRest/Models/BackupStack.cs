namespace Builder.Backups.PgBackRest.Models;

// The parts of a Compose stack that regular backups use, as its Compose file describes them.
public sealed record BackupStack
{
    public required string Project { get; init; }
    public required string DatabaseContainer { get; init; }

    // The files, project and env files the stack was started with, so Compose changes that stack and no other.
    public required IReadOnlyList<string> ComposeArguments { get; init; }

    // The folder Compose ran in, which for a stack started from a checkout is the source.
    public required string WorkingDirectory { get; init; }
    public required string EnvironmentFile { get; init; }

    public required string DataPath { get; init; }
    public required string DatabaseUser { get; init; }
    public required string Image { get; init; }

    // pgBackRest only restores into the major version that made the backup.
    public required int PostgresMajor { get; init; }

    public required string DataVolume { get; init; }

    // Where Docker keeps the data volume on the host, when it says.
    public string? DataFolder { get; init; }
    public required string ClientVolume { get; init; }
    public required string ServerVolume { get; init; }

    // A host folder once backups are set up, otherwise the empty named volume Compose falls back to.
    public required string RepositorySource { get; init; }
    public required bool RepositoryIsFolder { get; init; }
}
