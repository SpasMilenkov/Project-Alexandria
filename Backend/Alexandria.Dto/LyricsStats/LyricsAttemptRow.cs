using Alexandria.Data.Models.Enumerators;

namespace Alexandria.Dto.LyricsStats;

/// <summary>One lyrics lookup as the trend buckets it: when it started and how it ended.</summary>
public sealed record LyricsAttemptRow(DateTime CreatedAt, LyricsStatus Status);
