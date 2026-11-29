using System.Text.Json;
using Alexandria.Common.Config;
using Alexandria.Common.Policies;
using Alexandria.Common.Services;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Enrichment;
using Alexandria.Dto.Files.Streaming;
using Alexandria.Dto.Policies;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Alexandria.Services.Storage.Policies;

public sealed partial class PolicyBackfillQueue(
    IOutbox outbox,
    ILogger<PolicyBackfillQueue> logger,
    IOptions<ProcessingCapabilities> capabilities) : IPolicyBackfillQueue
{
    private static readonly JsonSerializerOptions BackfillJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly bool _autoTaggingEnabled = capabilities.Value.AutoTaggingActive;
    private readonly bool _streamingEnabled = capabilities.Value.AdaptiveStreaming;

    public async Task<bool> EnqueueRuleAsync(PolicyRuleBackfill backfill, CancellationToken ct = default)
    {
        if (backfill.ActionType == PolicyActionType.AutoTag)
            return await EnqueueEnrichmentAsync(backfill, ct);

        if (backfill.ActionType == PolicyActionType.Transcode)
            return await EnqueueTranscodeAsync(backfill, ct);

        // Backup has no job to run yet
        return false;
    }

    public async Task<int> EnqueuePolicyAsync(DirectoryPolicyDto policy, DateTimeOffset cutoff,
        IReadOnlyList<Guid>? limitToSubtreesOf = null, IReadOnlyList<Guid>? limitToFileIds = null,
        CancellationToken ct = default)
    {
        var queued = 0;

        foreach (var rule in policy.Rules)
        {
            var backfill = new PolicyRuleBackfill
            {
                PolicyId = policy.Id,
                RuleId = rule.Id,
                ActionType = rule.ActionType,
                Cutoff = cutoff,
                LimitToSubtreesOf = limitToSubtreesOf,
                LimitToFileIds = limitToFileIds,
            };

            if (await EnqueueRuleAsync(backfill, ct)) queued++;
        }

        return queued;
    }

    private async Task<bool> EnqueueEnrichmentAsync(PolicyRuleBackfill backfill, CancellationToken ct)
    {
        if (!_autoTaggingEnabled)
        {
            LogEnrichmentSkippedDisabled(logger, backfill.PolicyId);
            return false;
        }

        var request = new EnrichmentBackfillRequest
        {
            PolicyId = backfill.PolicyId,
            RuleId = backfill.RuleId,
            Cutoff = backfill.Cutoff,
            LimitToSubtreesOf = backfill.LimitToSubtreesOf,
            LimitToFileIds = backfill.LimitToFileIds,
        };

        await outbox.EnqueueAsync(EnrichmentBackfill.BackfillRoutingKey,
            JsonSerializer.SerializeToUtf8Bytes(request, BackfillJsonOptions), ct);

        return true;
    }

    private async Task<bool> EnqueueTranscodeAsync(PolicyRuleBackfill backfill, CancellationToken ct)
    {
        if (!_streamingEnabled)
        {
            LogTranscodeSkippedDisabled(logger, backfill.PolicyId);
            return false;
        }

        var request = new TranscodeBackfillRequest
        {
            PolicyId = backfill.PolicyId,
            RuleId = backfill.RuleId,
            Cutoff = backfill.Cutoff,
            LimitToSubtreesOf = backfill.LimitToSubtreesOf,
            LimitToFileIds = backfill.LimitToFileIds,
        };

        await outbox.EnqueueAsync(TranscodeBackfill.BackfillRoutingKey,
            JsonSerializer.SerializeToUtf8Bytes(request, BackfillJsonOptions), ct);

        return true;
    }
}
