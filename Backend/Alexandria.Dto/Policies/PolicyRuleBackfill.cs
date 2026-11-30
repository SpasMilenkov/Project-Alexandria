using Alexandria.Data.Models.Enumerators;

namespace Alexandria.Dto.Policies;

/// <summary>One rule's sweep over the files that predate <see cref="Cutoff"/>.</summary>
public sealed record PolicyRuleBackfill
{
    public required Guid PolicyId { get; init; }
    public required Guid RuleId { get; init; }
    public required PolicyActionType ActionType { get; init; }
    public required DateTimeOffset Cutoff { get; init; }

    /// <summary>Null sweeps every folder the policy governs; otherwise only those inside these trees.</summary>
    public IReadOnlyList<Guid>? LimitToSubtreesOf { get; init; }

    /// <summary>Null sweeps every file in scope; otherwise only these.</summary>
    public IReadOnlyList<Guid>? LimitToFileIds { get; init; }
}
