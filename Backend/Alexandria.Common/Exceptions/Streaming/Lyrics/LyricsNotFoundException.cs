namespace Alexandria.Common.Exceptions.Streaming.Lyrics;

public class LyricsNotFoundException(Guid id) : NotFoundException($"Lyrics for song with {id} not found");