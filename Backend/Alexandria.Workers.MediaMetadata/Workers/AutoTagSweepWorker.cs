using System.Text;
using Alexandria.Common;
using Alexandria.Common.Config;
using Alexandria.Common.Policies;
using Alexandria.Common.Services;
using Alexandria.Services.Storage.AutoTagging;
using Alexandria.Workers.MediaMetadata.Queueing;
using Microsoft.Extensions.Options;

namespace Alexandria.Workers.MediaMetadata.Workers;

/// <summary>
/// Safety net for the auto-tag pipeline. Runs on a timer
/// (<c>Tagging:AutoTagSyncIntervalSeconds</c>) and does three jobs:
/// <list type="bullet">
/// <item><b>Backstop</b>: re-queues files whose enrichment committed but whose tag sync
/// was lost (worker crash between commit and enqueue) by pushing their file IDs into the
/// in-process <see cref="AutoTagQueueService"/>.</item>
/// <item><b>Outdated genres</b>: queues files whose genre tags no longer fit the taxonomy the
/// same way, so moving a subgenre to another parent also corrects songs tagged before.</item>
/// <item><b>Failed retry</b>: re-enqueues <c>media-metadata.enrich</c> for files whose
/// newest enrichment attempt is <c>Failed</c>/<c>MissingOutput</c> and older than
/// <c>Tagging:RetryCooldownHours</c> (default 24h), skipping client-encrypted files.
/// Stops once a file has failed <see cref="JobRetryPolicy.MaxAutoRetries"/> times.</item>
/// </list>
/// Registered only while <see cref="ProcessingCapabilities.AutoTaggingActive"/> holds.
/// </summary>
public partial class AutoTagSweepWorker(
    ILogger<AutoTagSweepWorker> logger,
    IOptions<AutoTaggingOptions> taggingOptions,
    IServiceProvider serviceProvider,
    AutoTagQueueService queue,
    IOptions<ProcessingCapabilities> capabilities) : BackgroundService
{
    private const string EnrichRoutingKey = "media-metadata.enrich";

    // When each file was last queued for outdated genres. A file whose stored analysis yields no
    // genre keeps its old tags, so it would otherwise be queued again on every sweep.
    private readonly Dictionary<Guid, DateTime> _outdatedGenresQueuedAt = [];
    private DateTime? _genresChangedAt;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var config = taggingOptions.Value;
        var interval = TimeSpan.FromSeconds(Math.Max(config.AutoTagSyncIntervalSeconds, 10));

        LogSweepStarted(logger, interval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = serviceProvider.CreateScope();
                await SweepAsync(scope, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LogSweepError(logger, ex);
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    internal async Task SweepAsync(IServiceScope scope, CancellationToken ct)
    {
        if (!capabilities.Value.AutoTaggingActive)
            return;

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var cooldown = taggingOptions.Value.RetryCooldown;

        // Backstop: recovery for files the in-process queue missed.
        var backstop = (await unitOfWork.EssentiaBatchFiles.GetAutoTagBackstopCandidatesAsync(ct)).ToList();
        foreach (var fileId in backstop)
        {
            await queue.QueueFileAsync(fileId, ct);
        }

        if (backstop.Count > 0)
            LogBackstopQueued(logger, backstop.Count);

        await QueueOutdatedGenresAsync(unitOfWork, ct);

        // Failed retry: re-trigger enrichment past the cooldown.
        var cutoff = DateTime.UtcNow.Add(-cooldown);
        var retry = (await unitOfWork.EssentiaBatchFiles.GetAutoTagRetryCandidatesAsync(cutoff, JobRetryPolicy.MaxAutoRetries, ct)).ToList();

        if (retry.Count == 0)
            return;

        var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();

        await unitOfWork.InTransactionAsync(async () =>
        {
            foreach (var fileId in retry)
                await outbox.EnqueueAsync(EnrichRoutingKey, Encoding.UTF8.GetBytes(fileId.ToString()), ct);
        }, ct);

        LogRetryQueued(logger, retry.Count);
    }

    private async Task QueueOutdatedGenresAsync(IUnitOfWork unitOfWork, CancellationToken ct)
    {
        // The API moves genres at startup, and this worker can start first. Files it queued before
        // the move were synced with the old parents, so they get another turn.
        var genresChangedAt = await unitOfWork.Tags.GetGenreTaxonomyChangedAtAsync(ct);
        if (genresChangedAt != _genresChangedAt)
        {
            _outdatedGenresQueuedAt.Clear();
            _genresChangedAt = genresChangedAt;
        }

        var outdated = await unitOfWork.Tags.GetFilesWithOutdatedGenreTagsAsync(ct);
        var now = DateTime.UtcNow;
        var retryBefore = now - taggingOptions.Value.RetryCooldown;
        var queued = 0;

        foreach (var fileId in outdated)
        {
            // Past the cooldown it is tried again, in case the sync failed
            if (_outdatedGenresQueuedAt.TryGetValue(fileId, out var queuedAt) && queuedAt > retryBefore) continue;

            await queue.QueueFileAsync(fileId, ct);
            _outdatedGenresQueuedAt[fileId] = now;
            queued++;
        }

        if (queued > 0)
            LogOutdatedGenresQueued(logger, queued);
    }
}
