namespace Alexandria.Common.Exceptions.Playlists;

/// <summary>The selection has songs, but none of them has a finished transcode to play.</summary>
public sealed class SongsNotReadyException()
    : RuleViolationException("None of these songs are ready to stream yet.");
