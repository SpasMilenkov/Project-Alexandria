using Alexandria.Dto.Moves;

namespace Alexandria.Api.Features.Storage.Directories.MoveDir;

public sealed class MoveDirResponse
{
    /// <summary>The folders that got another name because theirs was taken.</summary>
    public required IReadOnlyList<RenamedItemDto> Renamed { get; init; }
}
