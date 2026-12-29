namespace Alexandria.Api.Features.Storage.Directories.MoveDir;

public sealed class MoveDirRequest
{
    public required Guid[] DirectoryIds { get; set; }
    public Guid? DestinationId { get; set; }

    /// <summary>
    /// Names to give some of the folders, by id. Undoing a move sends the ones the move had to change.
    /// </summary>
    public Dictionary<Guid, string>? Names { get; set; }
}