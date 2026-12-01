namespace Alexandria.Common.Exceptions.Streaming;

public class StreamingRepresentationNotFoundException(Guid id)
    : NotFoundException($"Streaming representation '{id}' was not found.");