namespace Alexandria.Repositories.Projections;

/// <summary>One folder on the path that ends at <see cref="LeafId"/>.</summary>
internal sealed record TrashPathRow
{
    public required Guid LeafId { get; init; }
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required bool IsInTrash { get; init; }
}
