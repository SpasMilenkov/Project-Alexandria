namespace Alexandria.Dto.Files.Streaming;

/// <summary>A listen that was over before the server heard of it, such as one made offline.</summary>
public sealed class FinishedListen
{
    /// <summary>Chosen by the client and kept as the session's id, so a listen sent twice counts once.</summary>
    public Guid Id { get; init; }

    public Guid FileId { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset EndedAt { get; init; }
    public long StartPositionSeconds { get; init; }
    public long EndPositionSeconds { get; init; }

    // actual played seconds, reported by the client (excludes seek jumps)
    public long ListenedSeconds { get; init; }
    public bool PlaybackFinished { get; init; }
}
