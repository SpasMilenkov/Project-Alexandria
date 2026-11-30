namespace Alexandria.Repositories.Copying;

/// <summary>A copy that was just created, next to the file and version it was made from.</summary>
internal sealed record ClonedFile(Guid SourceFileId, Guid SourceVersionId, Guid FileId, Guid VersionId);