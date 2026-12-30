namespace Alexandria.Repositories.Projections;

/// <summary>A live folder that is being moved, is the destination, or is above one of those.</summary>
internal sealed record MoveFolderRow
{
    public required Guid Id { get; init; }
    public required Guid? ParentId { get; init; }
    public required string Name { get; init; }
}
