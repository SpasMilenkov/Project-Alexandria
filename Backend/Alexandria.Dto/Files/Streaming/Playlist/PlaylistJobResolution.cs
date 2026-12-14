namespace Alexandria.Dto.Files.Streaming.Playlist;

/// <summary>
/// One transcode for the resolver, on a live version of a live file: either a live Ready job
/// with a Ready representation, or one still queued or running (<paramref name="IsAwaiting"/>).
/// Fetched owner-wide in one query; the pure selection helper picks the winner per file.
/// </summary>
public sealed record ResolvableTranscodeRow(
    Guid JobId,
    Guid FileId,
    Guid VersionId,
    DateTime? CompletedAt,
    Guid? CurrentVersionId,
    bool IsAwaiting = false);

/// <summary>One candidate job for a single file's selection.</summary>
public sealed record PlaylistJobCandidate(
    Guid JobId,
    Guid VersionId,
    DateTime? CompletedAt);

/// <summary>
/// Winning job per file. A file whose only transcode is still queued or running has no job
/// yet. Files with neither are absent.
/// </summary>
public sealed record PlaylistJobResolution(
    Guid FileId,
    Guid? TranspilationJobId);