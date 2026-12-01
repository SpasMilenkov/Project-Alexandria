namespace Alexandria.Common.Exceptions.Policies;

public sealed class DirectoryPolicyExistsException(Guid directoryId)
    : ConflictException("This folder already has a policy.", "DirectoryId")
{
    public Guid DirectoryId { get; } = directoryId;
}