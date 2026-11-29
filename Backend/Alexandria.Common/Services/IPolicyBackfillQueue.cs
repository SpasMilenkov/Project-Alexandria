using Alexandria.Dto.Policies;

namespace Alexandria.Common.Services;

/// <summary>
/// Queues the sweeps that bring files already in a policy's folders up to its rules. Each sweep is
/// written to the outbox, so it has to run inside the caller's unit-of-work transaction and
/// commits with the change that calls for it.
/// </summary>
public interface IPolicyBackfillQueue
{
    /// <summary>
    /// Queues one rule's sweep. Returns false when the rule has no job to run (Backup) or its
    /// feature is turned off.
    /// </summary>
    Task<bool> EnqueueRuleAsync(PolicyRuleBackfill backfill, CancellationToken ct = default);

    /// <summary>
    /// Queues a sweep for every rule of <paramref name="policy"/>, each limited to the trees of
    /// <paramref name="limitToSubtreesOf"/> and to <paramref name="limitToFileIds"/> when given.
    /// Returns how many were queued.
    /// </summary>
    Task<int> EnqueuePolicyAsync(DirectoryPolicyDto policy, DateTimeOffset cutoff,
        IReadOnlyList<Guid>? limitToSubtreesOf = null, IReadOnlyList<Guid>? limitToFileIds = null,
        CancellationToken ct = default);
}
