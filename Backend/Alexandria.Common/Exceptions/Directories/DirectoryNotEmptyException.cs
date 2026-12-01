namespace Alexandria.Common.Exceptions.Directories;

/// <summary>
/// Raised by a delete without force on a folder that still has contents. The explorer reads the
/// conflict as its cue to ask before deleting everything inside.
/// </summary>
public class DirectoryNotEmptyException(Guid directoryId, int itemCount)
    : ConflictException(
        $"The folder still contains {itemCount} item(s). Delete its contents first or force the delete.")
{
    public Guid DirectoryId { get; } = directoryId;
    public int ItemCount { get; } = itemCount;
}