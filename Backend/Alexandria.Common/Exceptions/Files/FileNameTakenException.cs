namespace Alexandria.Common.Exceptions.Files;

/// <summary>Another live file in the folder already has the name.</summary>
public sealed class FileNameTakenException(string fileName, Guid? directoryId)
    : ConflictException($"A file named '{fileName}' already exists in this folder.")
{
    public string FileName { get; } = fileName;
    public Guid? DirectoryId { get; } = directoryId;
}