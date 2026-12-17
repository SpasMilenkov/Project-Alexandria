namespace Alexandria.Common.Exceptions.Playlists;

/// <summary>The selection resolves to more songs than one request may add.</summary>
public sealed class TooManySongsException(int songCount, int limit)
    : RuleViolationException(
        $"This selection has {songCount} songs, and you can add up to {limit} at a time. Try adding its subfolders separately.");
