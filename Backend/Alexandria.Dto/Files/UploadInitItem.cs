namespace Alexandria.Dto.Files;

public sealed record UploadInitItem
{
    public required string ContentType { get; init; }
    public required string Hash { get; init; }
    public required long ContentLength { get; init; }
    public required Guid? DirectoryId { get; init; }

    /// <summary>
    /// The name the file will be saved under. When it's given, no upload is started if the folder
    /// already has a file with that name that is encrypted or has the same content.
    /// </summary>
    public string? FileName { get; init; }
}
