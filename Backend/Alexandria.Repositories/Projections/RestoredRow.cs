namespace Alexandria.Repositories.Projections;

/// <summary>A chosen item after it came back, before its path is known.</summary>
internal sealed record RestoredRow
{
    public required Guid Id { get; init; }
    public required bool IsDirectory { get; init; }
    public required string Name { get; init; }
    public required Guid? ParentId { get; init; }
}
