using System.Text.Json;
using Alexandria.Common;
using Alexandria.Common.Config;
using Alexandria.Common.Repositories;
using Alexandria.Common.Services;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Policies;
using Alexandria.Services.Storage.Policies;
using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Alexandria.Tests.Unit.Policies;

public class PolicyDispatcherTests
{
    private static readonly Guid DirectoryId = Guid.NewGuid();
    private static readonly Guid FileId = Guid.NewGuid();

    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IDirectoryPolicyRepository _policies = Substitute.For<IDirectoryPolicyRepository>();
    private readonly IJobQueue _jobQueue = Substitute.For<IJobQueue>();
    private readonly IPreviewService _preview = Substitute.For<IPreviewService>();
    private readonly ProcessingCapabilities _capabilities = new();

    public PolicyDispatcherTests()
    {
        _unitOfWork.DirectoryPolicies.Returns(_policies);
    }

    private PolicyDispatcher CreateSut() =>
        new(_unitOfWork, _jobQueue, _preview, Options.Create(_capabilities),
            Substitute.For<ILogger<PolicyDispatcher>>());

    private void GivenRules(params PolicyRuleDto[] rules)
    {
        var policy = new DirectoryPolicyDto
        {
            Id = Guid.NewGuid(),
            DirectoryId = DirectoryId,
            Rules = rules,
        };

        _policies.ResolveEffectivePolicyAsync(DirectoryId, Arg.Any<CancellationToken>()).Returns(policy);
    }

    private static PolicyRuleDto Rule(PolicyActionType actionType, string parametersJson, int priority = 0) => new()
    {
        Id = Guid.NewGuid(),
        ActionType = actionType,
        TriggerType = PolicyTriggerType.AnyFile,
        TriggerValue = "*",
        Priority = priority,
        Parameters = JsonDocument.Parse(parametersJson).RootElement.Clone(),
    };

    private static FileFinalizedEvent AudioUpload() => new(
        FileId: FileId,
        VersionId: Guid.NewGuid(),
        DirectoryId: DirectoryId,
        MimeType: "audio/mpeg",
        FileName: "song.mp3",
        OwnerId: Guid.NewGuid(),
        IsNewVersion: false);

    [Fact]
    public async Task Backup_rule_is_skipped_and_later_rules_still_run()
    {
        GivenRules(
            Rule(PolicyActionType.Backup, """{ "destinationPath": "/backups/", "frequency": 0 }""", priority: 0),
            Rule(PolicyActionType.AutoTag, """{ "source": 1 }""", priority: 1));

        await CreateSut().DispatchAsync(AudioUpload());

        await _jobQueue.DidNotReceiveWithAnyArgs().QueueBackupAsync(default, null!, default);
        await _jobQueue.Received(1).QueueAutoTagAsync(FileId, Arg.Any<AutoTagParameters>(), "audio/mpeg",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Any_file_transcode_rule_skips_non_media_and_later_rules_still_run()
    {
        GivenRules(
            Rule(PolicyActionType.Transcode, """{ "audioRungs": [], "videoRungs": [], "generateThumbnail": true }""",
                priority: 0),
            Rule(PolicyActionType.AutoTag, """{ "source": 1 }""", priority: 1));

        var document = AudioUpload() with { MimeType = "application/pdf", FileName = "report.pdf" };

        await CreateSut().DispatchAsync(document);

        await _jobQueue.DidNotReceiveWithAnyArgs()
            .QueueTranspilationJobAsync(default, default, default, null!, default);
        await _jobQueue.Received(1).QueueAutoTagAsync(FileId, Arg.Any<AutoTagParameters>(), "application/pdf",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Any_file_transcode_rule_queues_audio()
    {
        GivenRules(Rule(PolicyActionType.Transcode,
            """{ "audioRungs": [], "videoRungs": [], "generateThumbnail": true }"""));

        var upload = AudioUpload();

        await CreateSut().DispatchAsync(upload);

        await _jobQueue.Received(1).QueueTranspilationJobAsync(upload.VersionId!.Value, FileId, upload.OwnerId,
            Arg.Any<TranscodeParameters>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Backup_only_policy_queues_nothing()
    {
        GivenRules(Rule(PolicyActionType.Backup, """{ "destinationPath": "/backups/", "frequency": 2 }"""));

        await CreateSut().DispatchAsync(AudioUpload());

        _jobQueue.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Audio_metadata_is_read_without_a_rule_when_tagging_is_on(bool insideDirectory)
    {
        _capabilities.Autotagging = true;
        var upload = AudioUpload() with { DirectoryId = insideDirectory ? DirectoryId : null };

        await CreateSut().DispatchAsync(upload, TestContext.Current.CancellationToken);

        await _preview.Received(1).GeneratePreviewAsync(upload.VersionId!.Value, upload.OwnerId,
            PreviewKind.Preview, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, "audio/mpeg")]
    [InlineData(true, "video/mp4")]
    [InlineData(true, "application/pdf")]
    public async Task Metadata_is_not_read_upfront_for_other_files_or_with_tagging_off(
        bool autotagging, string mimeType)
    {
        _capabilities.Autotagging = autotagging;

        await CreateSut().DispatchAsync(
            AudioUpload() with { MimeType = mimeType }, TestContext.Current.CancellationToken);

        _preview.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Audio_metadata_queue_failure_does_not_fail_the_upload()
    {
        _capabilities.Autotagging = true;
        _preview.GeneratePreviewAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<PreviewKind>(),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("database unavailable"));

        var act = () => CreateSut().DispatchAsync(AudioUpload(), TestContext.Current.CancellationToken);

        await act.Should().NotThrowAsync();
    }
}