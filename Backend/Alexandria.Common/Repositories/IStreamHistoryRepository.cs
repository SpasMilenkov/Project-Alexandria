using Alexandria.Data.Models;
using Alexandria.Dto.Files;
using Alexandria.Dto.Files.Streaming;
using Alexandria.Dto.Files.Streaming.Shuffle;
using Alexandria.Dto.Files.Streaming.Stats;

namespace Alexandria.Common.Repositories;

/// <summary>
/// Repository for <see cref="StreamHistory"/> and <see cref="StreamSession"/> persistence.
/// </summary>
public interface IStreamHistoryRepository : IRepository<StreamHistory>
{
    /// <summary>Creates and persists a new stream history row, returning the saved instance.</summary>
    Task<StreamHistory> CreateAsync(StreamHistory entity, CancellationToken ct = default);

    /// <summary>Persists changes to an existing stream history row and returns the updated instance.</summary>
    Task<StreamHistory> UpdateAsync(StreamHistory entity, CancellationToken ct = default);

    /// <summary>
    /// Returns the stream history for a specific user and file, or <c>null</c> if none exists.
    /// </summary>
    Task<StreamHistory?> GetByUserAndFileAsync(Guid userId, Guid fileId, CancellationToken ct = default);

    /// <summary>
    /// Returns the stream history row with the given id, scoped to the given user.
    /// Returns <c>null</c> when not found or the row belongs to a different user.
    /// </summary>
    Task<StreamHistory?> GetByIdAndUserIdAsync(Guid id, Guid userId, CancellationToken ct = default);

    /// <summary>Returns a paginated list of stream history rows for a user, applying optional filters.</summary>
    Task<PaginatedResult<StreamHistoryDto>> FindAsync(
        Guid userId,
        StreamHistoryQuery query,
        CancellationToken ct = default);

    /// <summary>Creates and persists a new session row, returning the saved instance.</summary>
    Task<StreamSession> CreateSessionAsync(StreamSession session, CancellationToken ct = default);

    /// <summary>
    /// Adds an open session under the id it already has, and the history row when this is the
    /// user's first listen of the file. Whatever is there already is left as it is, so repeating
    /// this is safe, also at the same time. Returns the saved session, or <c>null</c> when its id
    /// is taken by a session of another file or user.
    /// </summary>
    Task<StreamSession?> AddSessionOnceAsync(Guid userId, Guid fileId, StreamSession session,
        CancellationToken ct = default);

    /// <summary>Updates playback position and access time without rewriting listening counters.</summary>
    Task UpdatePositionAsync(Guid historyId, Guid userId, long positionSeconds, CancellationToken ct = default);

    /// <summary>Closes a session and updates its history atomically. Repeated closes return the saved history.</summary>
    Task<StreamHistory> CloseSessionAsync(StreamSession session, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Returns the session with the given id, or <c>null</c> if not found.
    /// </summary>
    Task<StreamSession?> GetSessionByIdAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>Returns all sessions for a given stream history row, ordered by start time ascending.</summary>
    Task<PaginatedResult<StreamSessionDto>> GetSessionsAsync(Guid streamHistoryId, int page = 1, int pageSize = 25,
        CancellationToken ct = default);

    /// <summary>
    /// Projects one row per closed session in the range for the stats compute pass.
    /// Single fetch, no paging: the caller buckets in memory.
    /// </summary>
    Task<IReadOnlyList<ListeningSessionRow>> GetListeningSessionRowsAsync(
        Guid userId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);

    /// <summary>Aggregates and limits qualified-play rankings for playable owner-scoped audio files.</summary>
    Task<IReadOnlyList<TopSongRankingRow>> GetTopSongsAsync(
        Guid userId, DateTime fromUtc, DateTime toUtc, int limit, CancellationToken ct = default);

    /// <summary>Ranks familiar playable audio using persisted history aggregates and an inactivity cutoff.</summary>
    Task<IReadOnlyList<JumpBackInRankingRow>> GetJumpBackInAsync(
        Guid userId, DateTime inactiveBeforeUtc, int limit, CancellationToken ct = default);

    /// <summary>
    /// Projects one lightweight row per history for the discovery metrics
    /// (first-seen dates live outside the stats period).
    /// </summary>
    Task<IReadOnlyList<ListeningHistoryRef>> GetListeningHistoryRefsAsync(
        Guid userId, CancellationToken ct = default, DateTime? beforeUtc = null);

    /// <summary>
    /// Lightweight closed-session rows for shuffle recency, scoped to the owner and
    /// the supplied source files. Filters live rows, closed sessions, positive
    /// listened time, and EndedAt within the cutoff. No paging; chunks file IDs.
    /// </summary>
    Task<IReadOnlyList<ShuffleListenRow>> GetShuffleListenRowsAsync(
        Guid userId, IReadOnlyList<Guid> sourceFileIds, DateTime asOfUtc,
        CancellationToken ct = default);
}
