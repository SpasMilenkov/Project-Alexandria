using Alexandria.Data.Models.Enumerators;

namespace Alexandria.Dto.Stats;

/// <summary>One job as the admin stats read it: how it ended and when it was created, started and finished.</summary>
public sealed record JobTimingRow(JobStatus Status, DateTime CreatedAt, DateTime? StartedAt, DateTime? CompletedAt);
