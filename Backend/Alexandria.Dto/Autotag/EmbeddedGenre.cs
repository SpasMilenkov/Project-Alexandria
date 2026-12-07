namespace Alexandria.Dto.Autotag;

/// <summary>A genre text found in stored media metadata, with the type of the files carrying it.</summary>
public sealed record EmbeddedGenre
{
    public required string Genre { get; init; }

    public required string MimeType { get; init; }
}
