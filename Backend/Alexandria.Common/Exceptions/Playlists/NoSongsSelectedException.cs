namespace Alexandria.Common.Exceptions.Playlists;

/// <summary>The selected files and folders hold no audio files.</summary>
public sealed class NoSongsSelectedException()
    : RuleViolationException("There are no songs in this selection.");
