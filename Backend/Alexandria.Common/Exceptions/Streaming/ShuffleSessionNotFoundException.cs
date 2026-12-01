namespace Alexandria.Common.Exceptions.Streaming;

public sealed class ShuffleSessionNotFoundException(Guid id)
    : NotFoundException($"Shuffle session with id {id} was not found.");