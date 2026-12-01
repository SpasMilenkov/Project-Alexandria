namespace Alexandria.Common.Exceptions.Files;

/// <summary>
/// Raised when a write names a draft revision other than the stored one, which means another tab
/// or device wrote the draft since this editor last saw it. Nothing is written.
/// </summary>
public sealed class FileDraftConflictException(Guid fileId, Guid? expectedRevision, Guid storedRevision)
    : ConflictException("The draft was changed somewhere else.")
{
    public Guid FileId { get; } = fileId;
    public Guid? ExpectedRevision { get; } = expectedRevision;
    public Guid StoredRevision { get; } = storedRevision;
}