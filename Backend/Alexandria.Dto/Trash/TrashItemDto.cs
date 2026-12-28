namespace Alexandria.Dto.Trash;

/// <summary>A deleted file or folder that can still be restored.</summary>
public sealed record TrashItemDto
{
    public required Guid Id { get; init; }
    public required bool IsDirectory { get; init; }
    public required string Name { get; init; }
    public required DateTime DeletedAt { get; init; }
    public required DateTime RestorableUntil { get; init; }

    /// <summary>For a folder, the files that were deleted together with it.</summary>
    public required long Size { get; init; }

    /// <summary>Files anywhere below the folder that were deleted together with it.</summary>
    public required int FileCount { get; init; }

    /// <summary>Subfolders at any depth that were deleted together with the folder.</summary>
    public required int DirectoryCount { get; init; }

    /// <summary>The folders above the item, outermost first. Empty for an item from Home.</summary>
    public required IReadOnlyList<TrashPathPart> Location { get; init; }
}
