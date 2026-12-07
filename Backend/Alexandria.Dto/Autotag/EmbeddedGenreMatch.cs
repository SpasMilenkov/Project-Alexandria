namespace Alexandria.Dto.Autotag;

/// <summary>A tag that every file with this genre text and type should carry.</summary>
public sealed record EmbeddedGenreMatch
{
    public required string Genre { get; init; }

    public required string MimeType { get; init; }

    public required Guid TagId { get; init; }
}
