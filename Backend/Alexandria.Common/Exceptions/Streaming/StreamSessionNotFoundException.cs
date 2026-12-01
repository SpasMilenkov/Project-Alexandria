namespace Alexandria.Common.Exceptions.Streaming;

public sealed class StreamSessionNotFoundException(Guid id)
    : NotFoundException($"Stream session with id {id} was not found.");