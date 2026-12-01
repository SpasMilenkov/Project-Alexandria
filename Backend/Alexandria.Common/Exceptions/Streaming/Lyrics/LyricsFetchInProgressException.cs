namespace Alexandria.Common.Exceptions.Streaming.Lyrics;

public class LyricsFetchInProgressException(Guid lyricsId)
    : ConflictException($"Lyrics {lyricsId} are still being fetched; try again once the current fetch finishes.");