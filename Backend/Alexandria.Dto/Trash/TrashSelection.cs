namespace Alexandria.Dto.Trash;

/// <summary>The deleted files and folders someone chose to restore.</summary>
public sealed record TrashSelection
{
    public Guid[] DirectoryIds { get; init; } = [];
    public Guid[] FileIds { get; init; } = [];
}
