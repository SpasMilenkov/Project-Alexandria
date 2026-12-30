namespace Alexandria.Repositories.Projections;

/// <summary>A deleted file that was chosen on its own and is about to come back.</summary>
internal sealed record RestoreFileRow
{
    public required Guid Id { get; init; }
    public required Guid? DirectoryId { get; init; }
    public required string Name { get; init; }
    public required DateTime DeletedAt { get; init; }
}
