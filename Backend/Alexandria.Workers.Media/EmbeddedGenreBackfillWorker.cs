using Alexandria.Common.Config;
using Alexandria.Services.Storage.AutoTagging;
using Microsoft.Extensions.Options;

namespace Alexandria.Workers.Media;

/// <summary>
/// Tags files that were processed before embedded genre tagging existed or was switched on, and
/// corrects tags after the genre aliases change. It runs once per start, because later files are
/// tagged when their metadata is saved. The periodic playlist sweep picks up the changes.
/// </summary>
public partial class EmbeddedGenreBackfillWorker(
    ILogger<EmbeddedGenreBackfillWorker> logger,
    IOptions<ProcessingCapabilities> capabilities,
    IServiceScopeFactory scopeFactory) : BackgroundService
{
    private static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!capabilities.Value.Autotagging)
        {
            LogDisabled(logger);
            return;
        }

        var delay = StartDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(delay, stoppingToken);

                using var scope = scopeFactory.CreateScope();
                var genreTags = scope.ServiceProvider.GetRequiredService<IEmbeddedGenreTagService>();
                var changed = await genreTags.BackfillAsync(stoppingToken);

                LogCompleted(logger, changed);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogFailed(logger, ex, RetryDelay);
                delay = RetryDelay;
            }
        }
    }
}
