namespace Alexandria.Common.Exceptions.Directories;

/// <summary>
/// A batch named folders that don't exist, are in the trash, or belong to someone else. The whole
/// batch is refused rather than applied to the folders that were found.
/// </summary>
public sealed class DirectoriesNotFoundException(IReadOnlyCollection<Guid> directoryIds)
    : NotFoundException("Some folders were not found.")
{
    public IReadOnlyCollection<Guid> DirectoryIds { get; } = directoryIds;
}
