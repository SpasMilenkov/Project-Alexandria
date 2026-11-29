namespace Alexandria.Dto.Files.Streaming;

/// <summary>Sweep one Transcode rule over the files created before <see cref="Cutoff"/>.</summary>
public sealed record TranscodeBackfillRequest
{
    public required Guid PolicyId { get; init; }
    public required Guid RuleId { get; init; }
    public required DateTimeOffset Cutoff { get; init; }

    /// <summary>
    /// When set, only the governed folders inside these folders' trees are swept, such as folders
    /// that were just moved. The worker expands the trees, so the message stays small.
    /// </summary>
    public IReadOnlyList<Guid>? LimitToSubtreesOf { get; init; }

    /// <summary>When set, only these files are swept, such as files that were just moved.</summary>
    public IReadOnlyList<Guid>? LimitToFileIds { get; init; }
}
