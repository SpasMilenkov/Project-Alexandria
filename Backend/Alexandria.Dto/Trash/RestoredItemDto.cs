using Alexandria.Dto.Directories;

namespace Alexandria.Dto.Trash;

/// <summary>A chosen file or folder that came back from the trash.</summary>
public sealed record RestoredItemDto
{
    public required Guid Id { get; init; }
    public required bool IsDirectory { get; init; }

    /// <summary>The name it has now, which is numbered when a live item had taken the old one.</summary>
    public required string Name { get; init; }

    /// <summary>The folders above the item, outermost first. Empty for an item in Home.</summary>
    public required IReadOnlyList<PathPartDto> Location { get; init; }
}
