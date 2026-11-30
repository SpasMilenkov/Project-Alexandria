using System.Linq.Expressions;
using Alexandria.Common;
using Alexandria.Common.Repositories;
using Alexandria.Common.Services;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files.Streaming;
using Alexandria.Workers.MediaTranspilation.Handlers;
using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Directory = System.IO.Directory;

namespace Alexandria.Tests.Unit.Streaming;

public class TranscodeSharedSegmentsTests : IDisposable
{
    private readonly Guid _jobId = Guid.NewGuid();
    private readonly Guid _versionId = Guid.NewGuid();
    private readonly string _outputRoot = Path.Combine(Path.GetTempPath(), $"transcode-test-{Guid.NewGuid():N}");

    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly ITranspilationJobRepository _transpilations = Substitute.For<ITranspilationJobRepository>();
    private readonly IContentStorageService _storage = Substitute.For<IContentStorageService>();
    private readonly IAudioTranspilationService _audio = Substitute.For<IAudioTranspilationService>();

    private readonly TranspilationJob _transpilation;

    public TranscodeSharedSegmentsTests()
    {
        Directory.CreateDirectory(_outputRoot);

        _transpilation = new TranspilationJob
        {
            Id = Guid.NewGuid(),
            JobId = _jobId,
            VersionId = _versionId,
            IsVideo = false,
            AudioRungs = [AudioRung.Kbps128],
        };

        var jobs = Substitute.For<IJobRepository>();
        jobs.TryClaimJobAsync(_jobId, Arg.Any<CancellationToken>()).Returns(true);

        var versions = Substitute.For<IFileVersionRepository>();
        versions.FirstOrDefaultAsync(Arg.Any<Expression<Func<FileVersion, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(new FileVersion { Id = _versionId, Size = 1, VersionNumber = 1, MimeType = "audio/mpeg" });

        _transpilations.GetByJobIdAsync(_jobId, Arg.Any<CancellationToken>()).Returns(_transpilation);

        _unitOfWork.Jobs.Returns(jobs);
        _unitOfWork.FileVersions.Returns(versions);
        _unitOfWork.TranspilationJobs.Returns(_transpilations);

        _audio.TranspileAsync(default, default!, default!, default!, default)
            .ReturnsForAnyArgs(new TranspilationOutput { RootDirectory = _outputRoot });
    }

    public void Dispose()
    {
        if (Directory.Exists(_outputRoot))
            Directory.Delete(_outputRoot, true);

        GC.SuppressFinalize(this);
    }

    private TranspilationJobHandler CreateSut()
    {
        var representations = Substitute.For<IStreamingRepresentationService>();
        representations.CreateRepresentationsAsync(default!, default)
            .ReturnsForAnyArgs(Enumerable.Empty<StreamingRepresentationDto>());

        return new TranspilationJobHandler(
            Substitute.For<ITranspilationJobService>(),
            representations,
            _storage,
            Substitute.For<IVideoTranspilationService>(),
            _audio,
            _unitOfWork,
            NullLogger<TranspilationJobHandler>.Instance);
    }

    private string OwnPrefix => $"{_versionId}/a/opus";

    private void GivenShared(string prefix) =>
        _transpilations.IsSegmentPrefixUsedByOthersAsync(prefix, _transpilation.Id, Arg.Any<CancellationToken>())
            .Returns(true);

    [Fact]
    public async Task A_copy_reencoding_keeps_the_source_segments_and_writes_under_its_own_version()
    {
        var sourcePrefix = $"{Guid.NewGuid()}/a/opus";
        _transpilation.SegmentPrefix = sourcePrefix;
        GivenShared(sourcePrefix);

        await CreateSut().HandleAsync(_jobId, TestContext.Current.CancellationToken);

        await _storage.DidNotReceiveWithAnyArgs().DeleteStreamingOutputByPrefixAsync(default!, default);
        await _storage.Received(1).UploadStreamingOutputAsync(_outputRoot, OwnPrefix, Arg.Any<CancellationToken>());
        _transpilation.SegmentPrefix.Should().Be(OwnPrefix);
    }

    [Fact]
    public async Task A_source_reencoding_while_a_copy_shares_its_prefix_writes_to_a_fresh_one()
    {
        _transpilation.SegmentPrefix = OwnPrefix;
        GivenShared(OwnPrefix);

        await CreateSut().HandleAsync(_jobId, TestContext.Current.CancellationToken);

        await _storage.DidNotReceiveWithAnyArgs().DeleteStreamingOutputByPrefixAsync(default!, default);
        _transpilation.SegmentPrefix.Should().StartWith($"{OwnPrefix}-").And.NotBe(OwnPrefix);
        await _storage.Received(1).UploadStreamingOutputAsync(
            _outputRoot, _transpilation.SegmentPrefix!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_unshared_reencode_replaces_its_segments_in_place()
    {
        _transpilation.SegmentPrefix = OwnPrefix;

        await CreateSut().HandleAsync(_jobId, TestContext.Current.CancellationToken);

        await _storage.Received(1).DeleteStreamingOutputByPrefixAsync(OwnPrefix, Arg.Any<CancellationToken>());
        await _storage.Received(1).UploadStreamingOutputAsync(_outputRoot, OwnPrefix, Arg.Any<CancellationToken>());
    }
}