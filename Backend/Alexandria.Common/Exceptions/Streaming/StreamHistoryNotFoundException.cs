namespace Alexandria.Common.Exceptions.Streaming;

public sealed class StreamHistoryNotFoundException(Guid id)
    : NotFoundException($"Stream history with id {id} was not found.");