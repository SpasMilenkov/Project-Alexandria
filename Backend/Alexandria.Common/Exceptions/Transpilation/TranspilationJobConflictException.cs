namespace Alexandria.Common.Exceptions.Transpilation;

public class TranspilationJobConflictException(Guid contentObjectId, Guid existingJobId)
    : ConflictException("This file already has an active transcoding job.")
{
    public Guid ContentObjectId { get; } = contentObjectId;
    public Guid ExistingJobId { get; } = existingJobId;
}