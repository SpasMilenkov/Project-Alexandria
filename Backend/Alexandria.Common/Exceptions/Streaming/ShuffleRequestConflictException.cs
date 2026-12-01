namespace Alexandria.Common.Exceptions.Streaming;

/// <summary>The player tells this conflict apart from an anchor conflict by its field.</summary>
public sealed class ShuffleRequestConflictException(Guid requestId)
    : ConflictException($"Request {requestId} was already used with different shuffle inputs.", "RequestId");