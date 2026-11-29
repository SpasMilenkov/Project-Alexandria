using System.Text.Json;
using Alexandria.Common.Config;
using Alexandria.Common.Policies;
using Alexandria.Common.Services;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Enrichment;
using Alexandria.Dto.Files.Streaming;
using Alexandria.Dto.Policies;
using Alexandria.Services.Storage.Policies;
using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Alexandria.Tests.Unit.Policies;

public class PolicyBackfillQueueTests
{
    private static readonly Guid PolicyId = Guid.NewGuid();
    private static readonly DateTimeOffset Cutoff = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IOutbox _outbox = Substitute.For<IOutbox>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private PolicyBackfillQueue CreateSut(bool autoTagging = true, bool streaming = true)
    {
        return new PolicyBackfillQueue(_outbox, Substitute.For<ILogger<PolicyBackfillQueue>>(),
            Options.Create(new ProcessingCapabilities
            {
                Autotagging = autoTagging,
                AudioAnalysis = autoTagging,
                AdaptiveStreaming = streaming,
            }));
    }

    private static PolicyRuleBackfill Backfill(PolicyActionType actionType, IReadOnlyList<Guid>? subtrees = null,
        IReadOnlyList<Guid>? files = null) => new()
    {
        PolicyId = PolicyId,
        RuleId = Guid.NewGuid(),
        ActionType = actionType,
        Cutoff = Cutoff,
        LimitToSubtreesOf = subtrees,
        LimitToFileIds = files,
    };

    private static DirectoryPolicyDto PolicyWith(params PolicyActionType[] actionTypes) => new()
    {
        Id = PolicyId,
        DirectoryId = Guid.NewGuid(),
        InheritedByChildren = true,
        Rules = actionTypes.Select(a => new PolicyRuleDto { Id = Guid.NewGuid(), PolicyId = PolicyId, ActionType = a })
            .ToList(),
    };

    private Func<byte[]?> CaptureBody(string routingKey)
    {
        byte[]? body = null;

        _outbox.When(o => o.EnqueueAsync(routingKey, Arg.Any<byte[]>(), Arg.Any<CancellationToken>()))
            .Do(call => body = call.ArgAt<byte[]>(1));

        return () => body;
    }

    [Fact]
    public async Task EnqueueRuleAsync_transcode_carriesBothLimits()
    {
        Guid[] subtrees = [Guid.NewGuid()];
        Guid[] files = [Guid.NewGuid(), Guid.NewGuid()];
        var body = CaptureBody(TranscodeBackfill.BackfillRoutingKey);

        var queued = await CreateSut().EnqueueRuleAsync(Backfill(PolicyActionType.Transcode, subtrees, files), Ct);

        queued.Should().BeTrue();
        var request = JsonSerializer.Deserialize<TranscodeBackfillRequest>(body()!, JsonOptions)!;
        request.PolicyId.Should().Be(PolicyId);
        request.Cutoff.Should().Be(Cutoff);
        request.LimitToSubtreesOf.Should().Equal(subtrees);
        request.LimitToFileIds.Should().Equal(files);
    }

    [Fact]
    public async Task EnqueueRuleAsync_autoTag_carriesBothLimits()
    {
        Guid[] subtrees = [Guid.NewGuid()];
        Guid[] files = [Guid.NewGuid()];
        var body = CaptureBody(EnrichmentBackfill.BackfillRoutingKey);

        var queued = await CreateSut().EnqueueRuleAsync(Backfill(PolicyActionType.AutoTag, subtrees, files), Ct);

        queued.Should().BeTrue();
        var request = JsonSerializer.Deserialize<EnrichmentBackfillRequest>(body()!, JsonOptions)!;
        request.LimitToSubtreesOf.Should().Equal(subtrees);
        request.LimitToFileIds.Should().Equal(files);
    }

    [Fact]
    public async Task EnqueueRuleAsync_noLimit_sweepsTheWholeScope()
    {
        var body = CaptureBody(TranscodeBackfill.BackfillRoutingKey);

        await CreateSut().EnqueueRuleAsync(Backfill(PolicyActionType.Transcode), Ct);

        var request = JsonSerializer.Deserialize<TranscodeBackfillRequest>(body()!, JsonOptions)!;
        request.LimitToSubtreesOf.Should().BeNull();
        request.LimitToFileIds.Should().BeNull();
    }

    [Fact]
    public async Task EnqueueRuleAsync_backup_queuesNothing()
    {
        var queued = await CreateSut().EnqueueRuleAsync(Backfill(PolicyActionType.Backup), Ct);

        queued.Should().BeFalse();
        await _outbox.DidNotReceiveWithAnyArgs().EnqueueAsync(default!, default!, Ct);
    }

    [Fact]
    public async Task EnqueueRuleAsync_featuresOff_queuesNothing()
    {
        var sut = CreateSut(autoTagging: false, streaming: false);

        (await sut.EnqueueRuleAsync(Backfill(PolicyActionType.AutoTag), Ct)).Should().BeFalse();
        (await sut.EnqueueRuleAsync(Backfill(PolicyActionType.Transcode), Ct)).Should().BeFalse();

        await _outbox.DidNotReceiveWithAnyArgs().EnqueueAsync(default!, default!, Ct);
    }

    [Fact]
    public async Task EnqueuePolicyAsync_countsOnlyTheSweepsItQueued()
    {
        var policy = PolicyWith(PolicyActionType.Transcode, PolicyActionType.AutoTag, PolicyActionType.Backup);

        var queued = await CreateSut(autoTagging: false).EnqueuePolicyAsync(policy, Cutoff, ct: Ct);

        queued.Should().Be(1);
        await _outbox.Received(1).EnqueueAsync(TranscodeBackfill.BackfillRoutingKey,
            Arg.Any<byte[]>(), Arg.Any<CancellationToken>());
    }
}
