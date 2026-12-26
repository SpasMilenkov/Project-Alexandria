using Alexandria.Common;
using Alexandria.Common.Config;
using Alexandria.Services.Storage.AutoTagging;
using Alexandria.Workers.MediaMetadata.Queueing;
using Alexandria.Workers.MediaMetadata.Workers;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Alexandria.Tests.Unit.MediaMetadata;

public class AutoTagSweepOutdatedGenreTests
{
    private static readonly DateTime Seeded = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task SweepAsync_file_that_stays_outdated_is_queued_once()
    {
        var queued = await QueuedAfterTwoSweepsAsync(Seeded, Seeded);

        queued.Should().Be(1);
    }

    [Fact]
    public async Task SweepAsync_genres_changed_between_sweeps_queues_the_file_again()
    {
        var queued = await QueuedAfterTwoSweepsAsync(Seeded, Seeded.AddMinutes(1));

        queued.Should().Be(2);
    }

    private static async Task<int> QueuedAfterTwoSweepsAsync(DateTime firstChange, DateTime secondChange)
    {
        var ct = TestContext.Current.CancellationToken;
        var fileId = Guid.NewGuid();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.Tags.GetGenreTaxonomyChangedAtAsync(ct).Returns(firstChange, secondChange);
        unitOfWork.EssentiaBatchFiles.GetAutoTagBackstopCandidatesAsync(ct).Returns([]);
        unitOfWork.EssentiaBatchFiles
            .GetAutoTagRetryCandidatesAsync(Arg.Any<DateTime>(), Arg.Any<int>(), ct)
            .Returns([]);
        unitOfWork.Tags.GetFilesWithOutdatedGenreTagsAsync(ct).Returns([fileId]);
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IUnitOfWork)).Returns(unitOfWork);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);
        var queue = new AutoTagQueueService();
        var sut = new AutoTagSweepWorker(NullLogger<AutoTagSweepWorker>.Instance,
            Options.Create(new AutoTaggingOptions()), provider, queue,
            Options.Create(new ProcessingCapabilities { Autotagging = true, AudioAnalysis = true }));

        await sut.SweepAsync(scope, ct);
        await sut.SweepAsync(scope, ct);

        var queued = 0;
        while (queue.Reader.TryRead(out var id))
        {
            id.Should().Be(fileId);
            queued++;
        }

        return queued;
    }
}
