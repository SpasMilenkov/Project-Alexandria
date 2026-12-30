namespace Alexandria.Repositories.Projections;

/// <summary>A deleted folder that is about to come back.</summary>
internal sealed record RestoreFolderRow
{
    public required Guid Id { get; init; }
    public required Guid? ParentId { get; init; }
    public required string Name { get; init; }
    public required DateTime DeletedAt { get; init; }

    /// <summary>False for a folder that only comes back because something inside it does.</summary>
    public required bool WithContents { get; init; }
}
