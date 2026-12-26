using Alexandria.Common.Config;
using Alexandria.Common.Repositories;
using Alexandria.Services.Storage.AutoTagging;
using Microsoft.Extensions.Options;

namespace Alexandria.Workers.Media;

/// <summary>
/// Tags files that were processed before embedded genre tagging existed or was switched on, and
/// corrects tags after the genre aliases or parents change. It runs once per start, because later
/// files are tagged when their metadata is saved, and again when the seeded genres change: the API
/// seeds them at startup, which can be after this worker's first run. The periodic playlist sweep
/// picks up the changes.
/// </summary>
public partial class EmbeddedGenreBackfillWorker(
    ILogger<EmbeddedGenreBackfillWorker> logger,
    IOptions<ProcessingCapabilities> capabilities,
    IServiceScopeFactory scopeFactory) : BackgroundService
{
    private static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!capabilities.Value.Autotagging)
        {
            LogDisabled(logger);
            return;
        }

        var delay = StartDelay;
        DateTime? appliedGenres = null;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(delay, stoppingToken);
                delay = CheckInterval;

                using var scope = scopeFactory.CreateScope();
                var tags = scope.ServiceProvider.GetRequiredService<ITagRepository>();

                // Read before the backfill, so a change during it is caught by the next check
                var genresChangedAt = await tags.GetGenreTaxonomyChangedAtAsync(stoppingToken);
                if (genresChangedAt == appliedGenres) continue;

                var genreTags = scope.ServiceProvider.GetRequiredService<IEmbeddedGenreTagService>();
                var changed = await genreTags.BackfillAsync(stoppingToken);

                appliedGenres = genresChangedAt;
                LogCompleted(logger, changed);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogFailed(logger, ex, CheckInterval);
            }
        }
    }
}
