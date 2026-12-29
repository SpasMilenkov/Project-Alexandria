namespace Alexandria.Dto.Moves;

/// <summary>What a move of folders changed.</summary>
public sealed record MovedDirectories
{
    /// <summary>
    /// The folders that got a new parent. Leaves out those that were already there, and those that
    /// travelled inside another moved folder.
    /// </summary>
    public required IReadOnlyList<Guid> Ids { get; init; }

    public required IReadOnlyList<RenamedItemDto> Renamed { get; init; }
}
