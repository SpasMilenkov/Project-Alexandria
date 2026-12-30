namespace Alexandria.Common.Exceptions.Files;

/// <summary>
/// A file that isn't encrypted would become the new version of an encrypted one, and leave its
/// contents readable by the server.
/// </summary>
public sealed class EncryptedFileExistsException(string fileName, Guid? directoryId)
    : ConflictException($"An encrypted file named '{fileName}' already exists in this folder.")
{
    public string FileName { get; } = fileName;
    public Guid? DirectoryId { get; } = directoryId;
}
