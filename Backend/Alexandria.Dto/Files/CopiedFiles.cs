using Alexandria.Dto.Moves;

namespace Alexandria.Dto.Files;

/// <summary>What a copy of files created.</summary>
public sealed record CopiedFiles
{
    public required IReadOnlyList<Guid> Ids { get; init; }

    /// <summary>The copies that got another name than their original because it was taken.</summary>
    public required IReadOnlyList<RenamedItemDto> Renamed { get; init; }
}
