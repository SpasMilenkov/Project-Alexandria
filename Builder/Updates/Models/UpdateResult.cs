namespace Builder.Updates.Models;

public sealed record UpdateResult
{
    public required string From { get; init; }
    public required string To { get; init; }

    // The backup made before the update, worded for its user. Null when an interrupted update was finished.
    public string? Backup { get; init; }
    public long KeptBytes { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = [];
}
