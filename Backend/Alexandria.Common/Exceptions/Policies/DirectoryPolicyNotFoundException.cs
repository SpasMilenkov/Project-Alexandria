namespace Alexandria.Common.Exceptions.Policies;

public sealed class DirectoryPolicyNotFoundException(Guid directoryId)
    : NotFoundException($"No policy found for directory {directoryId}.");