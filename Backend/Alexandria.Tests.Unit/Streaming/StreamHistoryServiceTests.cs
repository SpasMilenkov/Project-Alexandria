using System.Linq.Expressions;
using Alexandria.Common;
using Alexandria.Common.Exceptions.Files;
using Alexandria.Common.Exceptions.Streaming;
using Alexandria.Common.Repositories;
using Alexandria.Data.Models;
using Alexandria.Dto.Files.Streaming;
using Alexandria.Services.Streaming;
using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using File = Alexandria.Data.Models.File;
using FileMetadata = Alexandria.Data.Models.MediaMetadata;

namespace Alexandria.Tests.Unit.Streaming;

public class StreamHistoryServiceTests
{
    private static readonly Guid Owner = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly DateTime PreviousPlay = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IStreamHistoryRepository _histories = Substitute.For<IStreamHistoryRepository>();
    private readonly IMediaMetadataRepository _metadata = Substitute.For<IMediaMetadataRepository>();
    private readonly IFileRepository _files = Substitute.For<IFileRepository>();
    private readonly StreamHistory _history = new()
    {
        Id = Guid.NewGuid(), UserId = Owner, FileId = Guid.NewGuid(),
        QualifiedPlayCount = 2, LastPlayedAt = PreviousPlay, TotalListenedSeconds = 1200
    };

    private readonly StreamSession _session = new() { Id = Guid.NewGuid() };

    private StreamHistoryService CreateSut(double duration)
    {
        _session.StreamHistoryId = _history.Id;
        _unitOfWork.StreamingHistories.Returns(_histories);
        _unitOfWork.MediaMetadata.Returns(_metadata);
        _unitOfWork.Files.Returns(_files);
        _files.ExistsAsync(Arg.Any<Expression<Func<File, bool>>>(), Arg.Any<CancellationToken>()).Returns(true);
        _histories.GetSessionByIdAsync(_session.Id, Arg.Any<CancellationToken>()).Returns(_session);
        _histories.GetByIdAndUserIdAsync(_history.Id, Owner, Arg.Any<CancellationToken>()).Returns(_history);
        _histories.CloseSessionAsync(_session, Owner, Arg.Any<CancellationToken>()).Returns(_history);
        _metadata.GetFileDurationAsync(_history.FileId, Arg.Any<CancellationToken>()).Returns(duration);

        return new StreamHistoryService(_unitOfWork, NullLogger<StreamHistoryService>.Instance);
    }

    [Theory]
    [InlineData(29, 600, false)]
    [InlineData(30, 600, true)]
    [InlineData(9, 20, false)]
    [InlineData(10, 20, true)]
    [InlineData(29, 0, false)]
    [InlineData(30, 0, true)]
    public async Task CloseSessionAsync_counts_qualified_listening_without_marking_playback_finished(
        long listened, double duration, bool qualified)
    {
        var sut = CreateSut(duration);

        var result = await sut.CloseSessionAsync(_session.Id,
            new CloseSessionRequest { EndPositionSeconds = listened, ListenedSeconds = listened },
            Owner, TestContext.Current.CancellationToken);

        _session.IsQualifiedPlay.Should().Be(qualified);
        _session.PlaybackFinished.Should().BeFalse();
        result.HasFinished.Should().BeFalse();

        await _histories.Received(1).CloseSessionAsync(_session, Owner, TestContext.Current.CancellationToken);
        await _histories.DidNotReceive().UpdateAsync(Arg.Any<StreamHistory>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(600, 1, false, false)]
    [InlineData(180, 30, true, false)]
    [InlineData(600, 0, true, false)]
    [InlineData(600, 10, true, true)]
    [InlineData(599, 600, true, true)]
    public async Task CloseSessionAsync_finishing_requires_an_end_report_and_a_valid_end_position(
        long position, long listened, bool reportedFinished, bool finished)
    {
        var sut = CreateSut(600);

        await sut.CloseSessionAsync(_session.Id,
            new CloseSessionRequest
            {
                EndPositionSeconds = position, ListenedSeconds = listened, PlaybackFinished = reportedFinished
            }, Owner, TestContext.Current.CancellationToken);

        _session.PlaybackFinished.Should().Be(finished);
        _session.IsQualifiedPlay.Should().Be(listened >= 30);

        await _histories.Received(1).CloseSessionAsync(_session, Owner, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CloseSessionAsync_does_not_clear_finished_status_when_a_replay_is_paused()
    {
        _history.HasFinished = true;
        var sut = CreateSut(600);

        var result = await sut.CloseSessionAsync(_session.Id,
            new CloseSessionRequest { EndPositionSeconds = 30, ListenedSeconds = 30 },
            Owner, TestContext.Current.CancellationToken);

        result.HasFinished.Should().BeTrue();
        _session.PlaybackFinished.Should().BeFalse();
    }

    [Fact]
    public async Task CloseSessionAsync_already_closed_does_not_count_the_play_twice()
    {
        _session.EndedAt = PreviousPlay;
        var sut = CreateSut(600);

        var result = await sut.CloseSessionAsync(_session.Id,
            new CloseSessionRequest { EndPositionSeconds = 600, ListenedSeconds = 600, PlaybackFinished = true },
            Owner, TestContext.Current.CancellationToken);

        result.QualifiedPlayCount.Should().Be(2);
        result.TotalListenedSeconds.Should().Be(1200);
        result.HasFinished.Should().BeFalse();
        await _histories.DidNotReceive().CloseSessionAsync(Arg.Any<StreamSession>(), Arg.Any<Guid>(),
            Arg.Any<CancellationToken>());
        await _histories.DidNotReceive().UpdateAsync(Arg.Any<StreamHistory>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CloseSessionAsync_already_closed_still_checks_history_ownership()
    {
        _session.EndedAt = PreviousPlay;
        var sut = CreateSut(600);
        var otherUser = Guid.NewGuid();

        var close = () => sut.CloseSessionAsync(_session.Id,
            new CloseSessionRequest { EndPositionSeconds = 600, ListenedSeconds = 600 },
            otherUser, TestContext.Current.CancellationToken);

        await close.Should().ThrowAsync<StreamHistoryNotFoundException>();
        await _histories.DidNotReceive().CloseSessionAsync(Arg.Any<StreamSession>(), Arg.Any<Guid>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CloseSessionAsync_returns_the_repository_result_without_mutating_stale_history()
    {
        var sut = CreateSut(600);
        var persisted = new StreamHistory
        {
            Id = _history.Id, UserId = Owner, FileId = _history.FileId,
            QualifiedPlayCount = 5, TotalListenedSeconds = 1500, HasFinished = true,
        };

        _histories.CloseSessionAsync(_session, Owner, Arg.Any<CancellationToken>()).Returns(persisted);

        var result = await sut.CloseSessionAsync(_session.Id,
            new CloseSessionRequest { EndPositionSeconds = 30, ListenedSeconds = 30 },
            Owner, TestContext.Current.CancellationToken);

        result.TotalListenedSeconds.Should().Be(1500);
        result.QualifiedPlayCount.Should().Be(5);
        result.HasFinished.Should().BeTrue();
        _history.TotalListenedSeconds.Should().Be(1200);
        _history.QualifiedPlayCount.Should().Be(2);
    }

    [Fact]
    public async Task StartSessionAsync_existing_history_updates_position_without_rewriting_counters()
    {
        var sut = CreateSut(600);
        _histories.GetByUserAndFileAsync(Owner, _history.FileId, Arg.Any<CancellationToken>()).Returns(_history);
        _histories.CreateSessionAsync(Arg.Any<StreamSession>(), Arg.Any<CancellationToken>()).Returns(_session);

        var result = await sut.StartSessionAsync(
            new StartSessionRequest { FileId = _history.FileId, StartPositionSeconds = 10 },
            Owner, TestContext.Current.CancellationToken);

        result.Id.Should().Be(_session.Id);
        await _histories.Received(1).UpdatePositionAsync(_history.Id, Owner, 10, TestContext.Current.CancellationToken);
        await _histories.DidNotReceive().UpdateAsync(Arg.Any<StreamHistory>(), Arg.Any<CancellationToken>());
        _history.TotalListenedSeconds.Should().Be(1200);
        _history.QualifiedPlayCount.Should().Be(2);
    }

    [Fact]
    public async Task StartSessionAsync_file_not_owned_creates_nothing()
    {
        var sut = CreateSut(600);
        var foreignFileId = Guid.NewGuid();
        _files.ExistsAsync(Arg.Any<Expression<Func<File, bool>>>(), Arg.Any<CancellationToken>()).Returns(false);

        var act = () => sut.StartSessionAsync(
            new StartSessionRequest { FileId = foreignFileId, StartPositionSeconds = 0 },
            Owner, TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<FileRecordNotFoundException>();
        await _histories.DidNotReceive().CreateAsync(Arg.Any<StreamHistory>(), Arg.Any<CancellationToken>());
        await _histories.DidNotReceive().CreateSessionAsync(Arg.Any<StreamSession>(), Arg.Any<CancellationToken>());
    }

    private static FinishedListen Listen(Guid fileId, DateTimeOffset endedAt, long listened = 60) => new()
    {
        Id = Guid.NewGuid(), FileId = fileId, StartedAt = endedAt.AddSeconds(-listened), EndedAt = endedAt,
        EndPositionSeconds = listened, ListenedSeconds = listened,
    };

    private void AddsSessions() =>
        _histories.AddSessionOnceAsync(Owner, Arg.Any<Guid>(), Arg.Any<StreamSession>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<StreamSession>());

    [Fact]
    public async Task RecordListensAsync_keeps_the_times_it_is_given()
    {
        var sut = CreateSut(600);
        AddsSessions();
        var listen = Listen(_history.FileId, new DateTimeOffset(2026, 1, 2, 14, 0, 0, TimeSpan.FromHours(2)));

        await sut.RecordListensAsync([listen], Owner, TestContext.Current.CancellationToken);

        await _histories.Received(1).CloseSessionAsync(
            Arg.Is<StreamSession>(s => s.Id == listen.Id
                                       && s.StartedAt == new DateTime(2026, 1, 2, 11, 59, 0, DateTimeKind.Utc)
                                       && s.EndedAt == new DateTime(2026, 1, 2, 12, 0, 0, DateTimeKind.Utc)
                                       && s.IsQualifiedPlay),
            Owner, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RecordListensAsync_already_recorded_is_not_counted_again()
    {
        var sut = CreateSut(600);
        _histories.AddSessionOnceAsync(Owner, _history.FileId, Arg.Any<StreamSession>(), Arg.Any<CancellationToken>())
            .Returns(new StreamSession { Id = Guid.NewGuid(), EndedAt = PreviousPlay });

        await sut.RecordListensAsync([Listen(_history.FileId, PreviousPlay)], Owner,
            TestContext.Current.CancellationToken);

        await _histories.DidNotReceive().CloseSessionAsync(Arg.Any<StreamSession>(), Arg.Any<Guid>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordListensAsync_id_of_another_session_is_skipped()
    {
        var sut = CreateSut(600);
        _histories.AddSessionOnceAsync(Owner, _history.FileId, Arg.Any<StreamSession>(), Arg.Any<CancellationToken>())
            .Returns((StreamSession?)null);

        await sut.RecordListensAsync([Listen(_history.FileId, PreviousPlay)], Owner,
            TestContext.Current.CancellationToken);

        await _histories.DidNotReceive().CloseSessionAsync(Arg.Any<StreamSession>(), Arg.Any<Guid>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordListensAsync_clock_slightly_ahead_is_pulled_back_and_far_ahead_is_skipped()
    {
        var sut = CreateSut(600);
        AddsSessions();
        var slightly = Listen(_history.FileId, DateTimeOffset.UtcNow.AddMinutes(2));
        var far = Listen(_history.FileId, DateTimeOffset.UtcNow.AddHours(1));

        await sut.RecordListensAsync([slightly, far], Owner, TestContext.Current.CancellationToken);

        await _histories.Received(1).CloseSessionAsync(
            Arg.Is<StreamSession>(s => s.Id == slightly.Id && s.EndedAt <= DateTime.UtcNow && s.StartedAt <= s.EndedAt),
            Owner, TestContext.Current.CancellationToken);
        await _histories.DidNotReceive().AddSessionOnceAsync(Arg.Any<Guid>(), Arg.Any<Guid>(),
            Arg.Is<StreamSession>(s => s.Id == far.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordListensAsync_file_without_metadata_uses_the_rule_for_an_unknown_length()
    {
        var sut = CreateSut(600);
        AddsSessions();
        _metadata.FirstOrDefaultAsync(Arg.Any<Expression<Func<FileMetadata, bool>>>(), Arg.Any<CancellationToken>())
            .Returns((FileMetadata?)null);

        await sut.RecordListensAsync([Listen(_history.FileId, PreviousPlay, 30)], Owner,
            TestContext.Current.CancellationToken);

        await _histories.Received(1).CloseSessionAsync(
            Arg.Is<StreamSession>(s => s.IsQualifiedPlay), Owner, TestContext.Current.CancellationToken);
    }
}
