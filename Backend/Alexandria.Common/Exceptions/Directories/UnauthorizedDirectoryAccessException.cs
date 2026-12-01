namespace Alexandria.Common.Exceptions.Directories;

/// <summary>
/// The directory belongs to someone else. It surfaces as not found, so a caller can't probe for
/// other users' directories.
/// </summary>
public class UnauthorizedDirectoryAccessException : NotFoundException
{
    public Guid DirectoryId { get; }
    public Guid UserId { get; }

    public UnauthorizedDirectoryAccessException(Guid directoryId, Guid userId)
        : base($"User '{userId}' does not have access to directory '{directoryId}'.")
    {
        DirectoryId = directoryId;
        UserId = userId;
    }
}