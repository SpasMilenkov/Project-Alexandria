namespace Builder.Updates.Models;

// The newest release on offer. Its label and file name are safe to use in a path.
public sealed record AvailableRelease
{
    public required string Label { get; init; }
    public required Version Number { get; init; }
    public required string Commit { get; init; }
    public required Uri Archive { get; init; }
    public required string Sha256 { get; init; }

    // Where its changes are described, for the user to open.
    public Uri? Notes { get; init; }
}
