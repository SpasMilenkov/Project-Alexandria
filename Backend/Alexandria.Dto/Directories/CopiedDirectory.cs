using Alexandria.Dto.Moves;

namespace Alexandria.Dto.Directories;

/// <summary>The folder a copy created at the destination, and the files copied into its tree.</summary>
public sealed record CopiedDirectory
{
    public required Guid DirectoryId { get; init; }

    public required IReadOnlyList<Guid> FileIds { get; init; }

    /// <summary>
    /// The new folder, when its original's name was taken. Everything inside it keeps its name.
    /// </summary>
    public required IReadOnlyList<RenamedItemDto> Renamed { get; init; }
}
