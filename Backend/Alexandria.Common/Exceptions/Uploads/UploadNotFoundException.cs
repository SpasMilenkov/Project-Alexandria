namespace Alexandria.Common.Exceptions.Uploads;

/// <summary>The upload doesn't exist, belongs to someone else, or was already finalized.</summary>
public sealed class UploadNotFoundException(Guid uploadId)
    : NotFoundException($"Upload {uploadId} was not found.")
{
    public Guid UploadId { get; } = uploadId;
}