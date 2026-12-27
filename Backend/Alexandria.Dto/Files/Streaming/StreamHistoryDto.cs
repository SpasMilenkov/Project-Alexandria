using Alexandria.Data.Models;

namespace Alexandria.Dto.Files.Streaming;

public sealed class StreamHistoryDto
{
    public Guid Id { get; init; }
    public Guid FileId { get; init; }
    public string Title { get; init; }
    public string? Artist { get; init; }
    public string? Album { get; init; }
    public double? Duration { get; init; }

    // Filled by the history page query only; null wherever the DTO is built from the entity alone.
    public bool? IsVideo { get; init; }

    /// <summary>Together with <see cref="CoverUpdatedAt"/>, gives clients a thumbnail URL they can cache.</summary>
    public Guid? CurrentVersionId { get; init; }

    public DateTime? CoverUpdatedAt { get; init; }

    public long PositionSeconds { get; init; }
    public long MaxPositionReachedSeconds { get; init; }
    public long TotalListenedSeconds { get; init; }
    public int QualifiedPlayCount { get; init; }
    public DateTime? LastPlayedAt { get; init; }
    public bool HasFinished { get; init; }
    public DateTime LastAccessedAt { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }

    public static StreamHistoryDto FromEntity(StreamHistory entity) => new()
    {
        Id = entity.Id,
        FileId = entity.FileId,
        PositionSeconds = entity.PositionSeconds,
        MaxPositionReachedSeconds = entity.MaxPositionReachedSeconds,
        TotalListenedSeconds = entity.TotalListenedSeconds,
        QualifiedPlayCount = entity.QualifiedPlayCount,
        LastPlayedAt = entity.LastPlayedAt,
        HasFinished = entity.HasFinished,
        LastAccessedAt = entity.LastAccessedAt,
        CreatedAt = entity.CreatedAt,
        UpdatedAt = entity.UpdatedAt,
    };
}
