using Alexandria.Common;
using Alexandria.Common.Config;
using Alexandria.Common.Exceptions.Infrastructure;
using Alexandria.Common.Helpers;
using Alexandria.Common.Policies;
using Alexandria.Common.Services;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Policies;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Alexandria.Services.Storage.Policies;

public sealed partial class PolicyDispatcher(
    IUnitOfWork unitOfWork,
    IJobQueue jobQueue,
    IPreviewService previewService,
    IOptions<ProcessingCapabilities> capabilities,
    ILogger<PolicyDispatcher> logger)
    : IPolicyDispatcher
{
    public async Task DispatchAsync(FileFinalizedEvent ev, CancellationToken ct = default)
    {
        await ApplyPolicyAsync(ev, ct);
        await QueueAudioMetadataAsync(ev, ct);
    }

    // Genre tags come from metadata the media job reads. Without this, a song would stay untagged
    // until someone opened it. A transcode rule may have queued the same job, which is then reused.
    private async Task QueueAudioMetadataAsync(FileFinalizedEvent ev, CancellationToken ct)
    {
        if (!capabilities.Value.Autotagging || !AutoTagSupportedFileTypes.IsSupported(ev.MimeType)) return;
        if (ev.VersionId is not { } versionId) return;

        try
        {
            await previewService.GeneratePreviewAsync(versionId, ev.OwnerId, ct: ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            LogAudioMetadataQueueFailed(logger, ex, ev.FileId);
        }
    }

    private async Task ApplyPolicyAsync(FileFinalizedEvent ev, CancellationToken ct)
    {
        if (ev.DirectoryId is null) return;

        DirectoryPolicyDto? policy;

        try
        {
            policy = await unitOfWork.DirectoryPolicies
                .ResolveEffectivePolicyAsync(ev.DirectoryId.Value, ct);
        }
        catch (Exception ex)
        {
            LogPolicyResolutionFailed(logger, ex, ev.DirectoryId.Value, ev.FileId);
            return;
        }

        if (policy is null) return;

        foreach (var rule in policy.Rules.OrderBy(r => r.Priority))
        {
            if (ev.IsNewVersion && !rule.ApplyOnNewVersion) continue;
            if (!PolicyRuleTrigger.Matches(rule.TriggerType, rule.TriggerValue, ev.MimeType)) continue;

            // Older backup rules are kept, but there is no backup job to run them yet
            if (rule.ActionType == PolicyActionType.Backup)
            {
                LogBackupRuleSkipped(logger, rule.Id, ev.FileId);
                continue;
            }

            if (rule.ActionType == PolicyActionType.Transcode && !TranscodeSupportedFileTypes.IsSupported(ev.MimeType))
            {
                LogTranscodeRuleSkipped(logger, rule.Id, ev.FileId, ev.MimeType);
                continue;
            }

            try
            {
                var parameters = PolicyRuleParametersResolver.ResolveFromDto(rule);

                await (parameters switch
                {
                    TranscodeParameters p => jobQueue.QueueTranspilationJobAsync(
                        ev.VersionId ?? throw new InvalidOperationException(), ev.FileId, ev.OwnerId, p, ct),
                    BackupParameters p => jobQueue.QueueBackupAsync(ev.FileId, p, ct),
                    AutoTagParameters p => jobQueue.QueueAutoTagAsync(ev.FileId, p, ev.MimeType, ct),
                    _ => Task.CompletedTask
                });

                LogJobQueued(logger, rule.ActionType.ToString(), ev.FileId, rule.Id);
            }
            catch (MessageBrokerUnavailableException ex)
            {
                LogRuleDispatchSkipped(logger, rule.Id, ev.FileId, ex.Message);
            }
            catch (Exception ex)
            {
                LogRuleDispatchFailed(logger, ex, rule.Id, ev.FileId);
            }
        }
    }
}