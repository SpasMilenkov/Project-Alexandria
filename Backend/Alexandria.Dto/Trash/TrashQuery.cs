namespace Alexandria.Dto.Trash;

public sealed record TrashQuery
{
    /// <summary>
    /// Matches names at any depth. Without it, the list holds one row per deletion, and what was
    /// deleted along with a folder is left to the folder's own contents.
    /// </summary>
    public string? NameContains { get; init; }

    /// <summary>A whole UTC day, included in the result.</summary>
    public DateOnly? DeletedAfter { get; init; }

    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}
