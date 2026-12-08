namespace Builder.Backups.Models;

public sealed record DatabaseFacts
{
    public required long SizeBytes { get; init; }

    // Free space where Docker keeps the database, which is also where the test restore goes.
    public required long DockerFreeBytes { get; init; }

    // The database's data folder on this machine, when Docker reports one.
    public string? DataPath { get; init; }
}
