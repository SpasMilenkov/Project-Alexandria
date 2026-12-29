namespace Alexandria.Dto.Files;

/// <summary>
/// Where a file is, and what its current version holds. The hash of an encrypted version is the
/// hash of its encrypted bytes.
/// </summary>
public sealed record StoredFileContent(Guid? DirectoryId, string Name, byte[] Hash, bool IsEncrypted);
