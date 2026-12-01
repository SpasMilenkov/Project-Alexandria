namespace Alexandria.Common.Exceptions.Streaming;

public sealed class StreamSessionAlreadyClosedException(Guid id)
    : ConflictException($"Stream session {id} has already been closed.");