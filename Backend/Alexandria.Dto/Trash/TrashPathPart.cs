namespace Alexandria.Dto.Trash;

/// <summary>One folder on the way to a deleted item, which may be in the trash itself.</summary>
public sealed record TrashPathPart
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required bool IsInTrash { get; init; }
}
