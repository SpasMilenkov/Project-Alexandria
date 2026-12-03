namespace Alexandria.Dto.Files;

/// <param name="FileId">
/// The file the upload was saved to. Null on failure, and on a repeated request for an upload that
/// had already finished, since the upload row doesn't record which file it went to.
/// </param>
public sealed record UploadFinalizeResult(
    Guid UploadId,
    bool Success,
    string? Error,
    Guid? FileId);
