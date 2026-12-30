namespace Alexandria.Repositories.Projections;

/// <summary>What was deleted together with one folder.</summary>
internal sealed record TrashFolderTotals
{
    public required Guid DirectoryId { get; init; }
    public required int FileCount { get; init; }
    public required int DirectoryCount { get; init; }
    public required long Size { get; init; }
}
