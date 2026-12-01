namespace Alexandria.Common.Exceptions.Streaming.Lyrics;

/// <summary>A lyrics change that can't apply to these lyrics, such as refetching user-submitted ones.</summary>
public sealed class LyricsRequestRejectedException(string reason)
    : RuleViolationException(reason);