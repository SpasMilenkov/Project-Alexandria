namespace Alexandria.Common.Exceptions.Files;

/// <summary>
/// A batch named files that don't exist, are in the trash, or belong to someone else. The whole
/// batch is refused rather than applied to the files that were found.
/// </summary>
public sealed class FilesNotFoundException(IReadOnlyCollection<Guid> fileIds)
    : NotFoundException("Some files were not found.")
{
    public IReadOnlyCollection<Guid> FileIds { get; } = fileIds;
}