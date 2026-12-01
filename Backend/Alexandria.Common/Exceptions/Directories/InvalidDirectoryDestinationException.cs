namespace Alexandria.Common.Exceptions.Directories;

/// <summary>The destination is missing or belongs to someone else.</summary>
public class InvalidDirectoryDestinationException : NotFoundException
{
    public Guid DestinationId { get; }

    public InvalidDirectoryDestinationException(Guid destinationId)
        : base($"Directory '{destinationId}' is not a valid move destination.")
    {
        DestinationId = destinationId;
    }

    public InvalidDirectoryDestinationException(Guid destinationId, string reason)
        : base($"Directory '{destinationId}' is not a valid move destination: {reason}")
    {
        DestinationId = destinationId;
    }
}