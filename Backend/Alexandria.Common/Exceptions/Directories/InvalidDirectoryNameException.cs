namespace Alexandria.Common.Exceptions.Directories;

public class InvalidDirectoryNameException : InvalidInputException
{
    public string DirectoryName { get; }

    public InvalidDirectoryNameException(string directoryName, string reason)
        : base($"Invalid directory name '{directoryName}': {reason}", "Name")
    {
        DirectoryName = directoryName;
    }
}