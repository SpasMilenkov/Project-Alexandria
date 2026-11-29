using System.Linq.Expressions;
using System.Text;
using Alexandria.Common;
using Alexandria.Common.Config;
using Alexandria.Common.Policies;
using Alexandria.Common.Repositories;
using Alexandria.Common.Services;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Enrichment;
using Alexandria.Dto.Policies;
using Alexandria.Services.Storage.Policies;
using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Directory = Alexandria.Data.Models.Directory;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Tests.Unit.AutoTagging;

public class EnrichmentBackfillServiceTests
{
    private static readonly Guid PolicyId = Guid.NewGuid();
    private static readonly Guid RuleId = Guid.NewGuid();
    private static readonly Guid RootDir = Guid.NewGuid();
    private static readonly Guid ChildDir = Guid.NewGuid();
    private static readonly DateTime PolicyCreatedAt = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime RuleCreatedAt = PolicyCreatedAt.AddHours(2);
    private static readonly DateTime RuleUpdatedAt = RuleCreatedAt.AddHours(2);

    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IOutbox _outbox = Substitute.For<IOutbox>();
    private readonly IDirectoryPolicyRepository _policies = Substitute.For<IDirectoryPolicyRepository>();
    private readonly IDirectoryRepository _directories = Substitute.For<IDirectoryRepository>();
    private readonly IFileRepository _files = Substitute.For<IFileRepository>();
    private readonly IEssentiaBatchFileRepository _batchFiles = Substitute.For<IEssentiaBatchFileRepository>();
    private readonly IFileEnrichmentRepository _enrichments = Substitute.For<IFileEnrichmentRepository>();

    public EnrichmentBackfillServiceTests()
    {
        _unitOfWork.DirectoryPolicies.Returns(_policies);
        _unitOfWork.Directories.Returns(_directories);
        _unitOfWork.Files.Returns(_files);
        _unitOfWork.EssentiaBatchFiles.Returns(_batchFiles);
        _unitOfWork.FileEnrichments.Returns(_enrichments);
    }

    private EnrichmentBackfillService CreateSut(bool enabled = true, bool audioAnalysis = true)
    {
        return new EnrichmentBackfillService(
            _unitOfWork, _outbox,
            Substitute.For<ILogger<EnrichmentBackfillService>>(),
            Options.Create(new ProcessingCapabilities { Autotagging = enabled, AudioAnalysis = audioAnalysis }));
    }

    private DirectoryPolicy GivenPolicy(bool inherited = false)
    {
        var policy = new DirectoryPolicy
        {
            Id = PolicyId,
            DirectoryId = RootDir,
            InheritedByChildren = inherited,
            CreatedAt = PolicyCreatedAt,
            Rules = [new PolicyRule
            {
                Id = RuleId,
                PolicyId = PolicyId,
                ActionType = PolicyActionType.AutoTag,
                TriggerType = PolicyTriggerType.AnyFile,
                CreatedAt = RuleCreatedAt,
                UpdatedAt = RuleUpdatedAt
            }]
        };

        _policies.GetByIdAsync(PolicyId, Arg.Any<CancellationToken>()).Returns(policy);
        _directories.GetAllSubDirectoriesAsync(RootDir, Arg.Any<CancellationToken>())
            .Returns(new List<Directory> { new() { Id = ChildDir, Name = "child", ParentId = RootDir } });

        return policy;
    }

    private static EnrichmentBackfillRequest Request(DateTime cutoff) => new()
    {
        PolicyId = PolicyId,
        RuleId = RuleId,
        Cutoff = new DateTimeOffset(cutoff),
    };

    [Fact]
    public async Task BackfillRuleAsync_missing_policy_returns_empty()
    {
        var result = await CreateSut().BackfillRuleAsync(Request(RuleCreatedAt),
            TestContext.Current.CancellationToken);

        result.Should().Be(new EnrichmentBackfillResult(0, 0, 0));
        await _outbox.DidNotReceiveWithAnyArgs().EnqueueAsync(default!, default!, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("deleted")]
    [InlineData("transcode")]
    public async Task BackfillRuleAsync_no_live_autotag_rule_does_not_scan_or_publish(string state)
    {
        var policy = GivenPolicy();
        var rule = policy.Rules.Single();

        if (state == "missing")
            policy.Rules.Clear();
        else if (state == "deleted")
            rule.DeletedAt = RuleUpdatedAt;
        else
            rule.ActionType = PolicyActionType.Transcode;

        var result = await CreateSut().BackfillRuleAsync(Request(RuleCreatedAt),
            TestContext.Current.CancellationToken);

        result.Should().Be(new EnrichmentBackfillResult(0, 0, 0));
        await _batchFiles.DidNotReceive().GetEnrichmentBackfillCandidatesAsync(
            Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<DateTime>(), Arg.Any<IReadOnlyCollection<Guid>?>(),
            Arg.Any<CancellationToken>());
        await _outbox.DidNotReceiveWithAnyArgs().EnqueueAsync(default!, default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task BackfillRuleAsync_autotagging_disabled_does_not_publish()
    {
        GivenPolicy();

        var result = await CreateSut(enabled: false).BackfillRuleAsync(Request(RuleCreatedAt),
            TestContext.Current.CancellationToken);

        result.Should().Be(new EnrichmentBackfillResult(0, 0, 0));
        await _outbox.DidNotReceiveWithAnyArgs().EnqueueAsync(default!, default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task BackfillRuleAsync_audio_analysis_disabled_skips_candidate_query_and_publish()
    {
        GivenPolicy();

        var result = await CreateSut(audioAnalysis: false).BackfillRuleAsync(Request(RuleCreatedAt),
            TestContext.Current.CancellationToken);

        result.Should().Be(new EnrichmentBackfillResult(0, 0, 0));
        await _batchFiles.DidNotReceiveWithAnyArgs().GetEnrichmentBackfillCandidatesAsync(default!, default, default, default);
        await _outbox.DidNotReceiveWithAnyArgs().EnqueueAsync(default!, default!, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(false, FileGroups.Audio, 1)]
    [InlineData(true, FileGroups.Audio, 2)]
    [InlineData(true, FileGroups.Images, 0)]
    [InlineData(true, FileGroups.Documents, 0)]
    public async Task BackfillRuleAsync_rule_change_backfills_only_matching_supported_unenriched_files(
        bool updated, string groups, int expectedPublished)
    {
        var policy = GivenPolicy();
        var rule = policy.Rules.Single();
        rule.TriggerType = PolicyTriggerType.FileGroup;
        rule.TriggerValue = groups;
        var cutoff = RuleCreatedAt;

        if (updated)
            cutoff = RuleUpdatedAt;

        var gapFile = new File
        {
            Id = Guid.NewGuid(), Name = "gap.mp3", MimeType = "audio/mpeg", DirectoryId = RootDir,
            CreatedAt = PolicyCreatedAt.AddHours(1)
        };
        var laterFile = new File
        {
            Id = Guid.NewGuid(), Name = "later.mp3", MimeType = "audio/mpeg", DirectoryId = RootDir,
            CreatedAt = RuleCreatedAt.AddHours(1)
        };
        var enriched = new File
        {
            Id = Guid.NewGuid(), Name = "enriched.mp3", MimeType = "audio/mpeg", DirectoryId = RootDir,
            CreatedAt = PolicyCreatedAt
        };
        var pdf = new File
        {
            Id = Guid.NewGuid(), Name = "doc.pdf", MimeType = "application/pdf", DirectoryId = RootDir,
            CreatedAt = PolicyCreatedAt
        };
        var files = new[] { gapFile, laterFile, enriched, pdf };

        _batchFiles.GetEnrichmentBackfillCandidatesAsync(
                Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<DateTime>(), Arg.Any<IReadOnlyCollection<Guid>?>(),
                Arg.Any<CancellationToken>())
            .Returns(call => files.Where(EnrichmentBackfill.BuildScopeFilter(
                    call.ArgAt<IReadOnlyCollection<Guid>>(0), call.Arg<DateTime>()).Compile())
                .Select(f => new EnrichmentBackfillCandidate(f.Id, f.MimeType)).ToList());
        _enrichments.HasSuccessfulAutoTagEnrichmentAsync(enriched.Id, Arg.Any<CancellationToken>())
            .Returns(true);

        var result = await CreateSut().BackfillRuleAsync(Request(cutoff), TestContext.Current.CancellationToken);

        result.Published.Should().Be(expectedPublished);
        await _batchFiles.Received(1).GetEnrichmentBackfillCandidatesAsync(
            Arg.Any<IReadOnlyCollection<Guid>>(), cutoff, Arg.Is<IReadOnlyCollection<Guid>?>(ids => ids == null),
            Arg.Any<CancellationToken>());
        var publishedIds = _outbox.ReceivedCalls()
            .Select(call => Guid.Parse(Encoding.UTF8.GetString((byte[])call.GetArguments()[1]!))).ToList();

        var expectedIds = new List<Guid>();

        if (expectedPublished > 0)
            expectedIds.Add(gapFile.Id);

        if (expectedPublished > 1)
            expectedIds.Add(laterFile.Id);

        publishedIds.Should().BeEquivalentTo(expectedIds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BackfillRuleAsync_inheritance_controls_directory_scope(bool inherited)
    {
        GivenPolicy(inherited);

        await CreateSut().BackfillRuleAsync(Request(RuleCreatedAt), TestContext.Current.CancellationToken);

        var expectedDirectories = new List<Guid> { RootDir };

        if (inherited)
            expectedDirectories.Add(ChildDir);

        await _batchFiles.Received(1).GetEnrichmentBackfillCandidatesAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == expectedDirectories.Count
                && expectedDirectories.All(ids.Contains)), RuleCreatedAt,
            Arg.Is<IReadOnlyCollection<Guid>?>(ids => ids == null), Arg.Any<CancellationToken>());
        await _directories.Received(inherited ? 1 : 0)
            .GetAllSubDirectoriesAsync(RootDir, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BackfillRuleAsync_inheritedPolicy_leavesSubfoldersWithTheirOwnRulesOut()
    {
        GivenPolicy(inherited: true);

        var overridden = new Directory { Id = Guid.NewGuid(), Name = "overridden", ParentId = RootDir };

        _directories.GetAllSubDirectoriesAsync(RootDir, Arg.Any<CancellationToken>())
            .Returns([new Directory { Id = ChildDir, Name = "child", ParentId = RootDir }, overridden]);
        _policies.GetWithRulesByDirectoryIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(
            [
                new DirectoryPolicy
                {
                    DirectoryId = overridden.Id,
                    InheritedByChildren = true,
                    Rules = [new PolicyRule { Id = Guid.NewGuid(), ActionType = PolicyActionType.Transcode }],
                },
            ]);

        await CreateSut().BackfillRuleAsync(Request(RuleCreatedAt), TestContext.Current.CancellationToken);

        await _batchFiles.Received(1).GetEnrichmentBackfillCandidatesAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2 && ids.Contains(RootDir) && ids.Contains(ChildDir)),
            RuleCreatedAt, Arg.Is<IReadOnlyCollection<Guid>?>(ids => ids == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BackfillRuleAsync_fileLimit_sweepsOnlyTheFoldersThoseFilesAreIn()
    {
        GivenPolicy(inherited: true);
        Guid[] moved = [Guid.NewGuid()];

        _files.FindAsync(Arg.Any<Expression<Func<File, bool>>>(), Arg.Any<CancellationToken>())
            .Returns([new File { Id = moved[0], Name = "track.mp3", MimeType = "audio/mpeg", DirectoryId = ChildDir }]);
        _policies.ResolveEffectivePolicyAsync(ChildDir, Arg.Any<CancellationToken>())
            .Returns(new DirectoryPolicyDto { Id = PolicyId });

        var request = Request(RuleCreatedAt) with { LimitToFileIds = moved };

        await CreateSut().BackfillRuleAsync(request, TestContext.Current.CancellationToken);

        await _batchFiles.Received(1).GetEnrichmentBackfillCandidatesAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { ChildDir })), RuleCreatedAt,
            Arg.Is<IReadOnlyCollection<Guid>?>(ids => ids != null && ids.SequenceEqual(moved)),
            Arg.Any<CancellationToken>());
        await _directories.DidNotReceiveWithAnyArgs().GetAllSubDirectoriesAsync(default, default);
    }
}
