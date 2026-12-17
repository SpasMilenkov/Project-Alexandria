using Alexandria.Common.Config;
using Alexandria.Common.Repositories;
using Alexandria.Dto.Enrichment;
using Alexandria.Services.Storage.AutoTagging;
using AwesomeAssertions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Alexandria.Tests.Unit.AutoTagging;

public class EnrichmentFailureServiceTests
{
    private static readonly DateTime LastAttempt = new(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);

    private readonly IEssentiaBatchFileRepository _batchFiles = Substitute.For<IEssentiaBatchFileRepository>();
    private readonly ProcessingCapabilities _capabilities = new() { Autotagging = true };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private EnrichmentFailureService CreateSut() =>
        new(_batchFiles, Options.Create(new AutoTaggingOptions { RetryCooldownHours = 24 }),
            Options.Create(_capabilities));

    private static EnrichmentFailureRow Row(int failedAttempts = 1, string? error = "batch timed out") =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Effnet", error, failedAttempts, LastAttempt);

    private void GivenFailures(params EnrichmentFailureRow[] rows) =>
        _batchFiles.GetCurrentFailuresAsync(Arg.Any<CancellationToken>()).Returns(rows);

    [Fact]
    public async Task next_attempt_follows_the_sweep_rules()
    {
        GivenFailures(Row(failedAttempts: 4), Row(failedAttempts: 5));

        var result = await CreateSut().GetFailuresAsync(1, 10, Ct);

        result.Failures.Items.Select(f => f.NextAttemptAt)
            .Should().Equal(LastAttempt.AddHours(24), null);
        result.NeedsRequeueCount.Should().Be(1);
        result.MaxAttempts.Should().Be(5);
    }

    [Fact]
    public async Task next_attempt_is_unknown_while_auto_tagging_is_off()
    {
        _capabilities.Autotagging = false;
        GivenFailures(Row());

        var result = await CreateSut().GetFailuresAsync(1, 10, Ct);

        result.Failures.Items.Should().ContainSingle().Which.NextAttemptAt.Should().BeNull();
    }

    [Fact]
    public async Task counts_cover_every_page()
    {
        GivenFailures(Row(), Row(), Row(error: "output file missing"));

        var result = await CreateSut().GetFailuresAsync(2, 2, Ct);

        result.Failures.Items.Should().ContainSingle();
        result.Failures.TotalCount.Should().Be(3);
        result.Failures.TotalPages.Should().Be(2);
        result.Reasons.Should().Equal(
            new EnrichmentFailureReasonCount(EnrichmentFailureReason.TimedOut, 2),
            new EnrichmentFailureReasonCount(EnrichmentFailureReason.NoResult, 1));
    }

    [Theory]
    [InlineData("batch timed out", EnrichmentFailureReason.TimedOut)]
    [InlineData("output directory missing", EnrichmentFailureReason.NoResult)]
    [InlineData("malformed per-file output", EnrichmentFailureReason.NoResult)]
    [InlineData("model load failed: RuntimeError: bad graph", EnrichmentFailureReason.ModelUnavailable)]
    [InlineData("could not reach the model process: broken pipe", EnrichmentFailureReason.ModelUnavailable)]
    [InlineData("classifier process exited with code -9 before finishing this file",
        EnrichmentFailureReason.ModelUnavailable)]
    [InlineData("Error while configuring MonoLoader: unsupported codec", EnrichmentFailureReason.AnalysisFailed)]
    [InlineData(null, EnrichmentFailureReason.AnalysisFailed)]
    public void reason_is_read_from_the_stored_error(string? error, EnrichmentFailureReason expected)
    {
        EnrichmentFailureService.ReasonFor(error).Should().Be(expected);
    }
}
