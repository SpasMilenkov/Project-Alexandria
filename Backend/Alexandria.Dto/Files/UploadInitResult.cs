using Alexandria.Data.Models.Enumerators;

namespace Alexandria.Dto.Files;

/// <summary>
/// The upload's ID and signed URL, the reason it was rejected, or why there is nothing to send.
/// </summary>
public sealed record UploadInitResult(
    Guid? UploadId,
    string? UploadUrl,
    string? Error,
    UploadSkipReason? Skipped = null);
