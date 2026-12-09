namespace Builder.Backups.Models;

// A Postgres container that belongs to an Alexandria stack, whether or not the Builder installed it.
public sealed record AlexandriaDatabase
{
    public required string ContainerId { get; init; }
    public required string ContainerName { get; init; }
    public required string Project { get; init; }
    public required bool Running { get; init; }
    public string Folder { get; init; } = string.Empty;
}
