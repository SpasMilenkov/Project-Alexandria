namespace Alexandria.Common.Exceptions.Transpilation;

/// <summary>
/// A batch named transcode jobs that don't exist, are deleted, or belong to someone else. The
/// whole batch is refused rather than applied to the jobs that were found.
/// </summary>
public sealed class TranspilationJobsNotFoundException(IReadOnlyCollection<Guid> jobIds)
    : NotFoundException("Some transcode jobs were not found.")
{
    public IReadOnlyCollection<Guid> JobIds { get; } = jobIds;
}
