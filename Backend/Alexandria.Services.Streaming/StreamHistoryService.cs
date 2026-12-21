using Alexandria.Common;
using Alexandria.Common.Exceptions.Files;
using Alexandria.Common.Exceptions.Streaming;
using Alexandria.Common.Services;
using Alexandria.Data.Models;
using Alexandria.Dto.Files;
using Alexandria.Dto.Files.Streaming;
using Microsoft.Extensions.Logging;

namespace Alexandria.Services.Streaming;

public sealed partial class StreamHistoryService(
    IUnitOfWork unitOfWork,
    ILogger<StreamHistoryService> logger) : IStreamHistoryService
{
    public async Task<StreamHistoryDto?> GetByFileAsync(Guid fileId, Guid userId, CancellationToken ct = default)
    {
        LogFetchingHistory(fileId, userId);
        var entity = await unitOfWork.StreamingHistories.GetByUserAndFileAsync(userId, fileId, ct);
        return entity is null ? null : StreamHistoryDto.FromEntity(entity);
    }


    public async Task<PaginatedResult<StreamHistoryDto>> FindAsync(Guid userId,
        StreamHistoryQuery query,
        CancellationToken ct = default)
    {
        LogFindingHistory(userId);
        return await unitOfWork.StreamingHistories.FindAsync(userId, query, ct);
    }

    public async Task<PaginatedResult<StreamSessionDto>> GetSessionsAsync(
        Guid streamHistoryId,
        Guid userId,
        int page = 1,
        int pageSize = 25,
        CancellationToken ct = default)
    {
        var history = await unitOfWork.StreamingHistories.GetByIdAndUserIdAsync(streamHistoryId, userId, ct)
                      ?? throw new StreamHistoryNotFoundException(streamHistoryId);

        return await unitOfWork.StreamingHistories.GetSessionsAsync(history.Id, page, pageSize, ct);
    }

    public async Task<StreamSessionDto> StartSessionAsync(
        StartSessionRequest request,
        Guid userId,
        CancellationToken ct = default)
    {
        LogStartingSession(request.FileId, userId);

        if (!await OwnsFileAsync(request.FileId, userId, ct))
            throw new FileRecordNotFoundException(request.FileId);

        var history = await unitOfWork.StreamingHistories.GetByUserAndFileAsync(userId, request.FileId, ct);

        if (history is null)
        {
            history = await unitOfWork.StreamingHistories.CreateAsync(new StreamHistory
            {
                UserId = userId,
                FileId = request.FileId,
                PositionSeconds = request.StartPositionSeconds,
                LastAccessedAt = DateTime.UtcNow,
            }, ct);

            LogCreatedHistory(history.Id, request.FileId, userId);
        }
        else
        {
            await unitOfWork.StreamingHistories.UpdatePositionAsync(
                history.Id, userId, request.StartPositionSeconds, ct);
        }

        var session = await unitOfWork.StreamingHistories.CreateSessionAsync(new StreamSession
        {
            StreamHistoryId = history.Id,
            StartPositionSeconds = request.StartPositionSeconds,
            StartedAt = DateTime.UtcNow,
        }, ct);

        LogSessionStarted(session.Id, history.Id);
        return StreamSessionDto.FromEntity(session);
    }

    public async Task<StreamHistoryDto> CloseSessionAsync(
        Guid sessionId,
        CloseSessionRequest request,
        Guid userId,
        CancellationToken ct = default)
    {
        LogClosingSession(sessionId, userId);

        var session = await unitOfWork.StreamingHistories.GetSessionByIdAsync(sessionId, ct)
                      ?? throw new StreamSessionNotFoundException(sessionId);

        var history = await unitOfWork.StreamingHistories.GetByIdAndUserIdAsync(session.StreamHistoryId, userId, ct)
                      ?? throw new StreamHistoryNotFoundException(session.StreamHistoryId);

        if (session.EndedAt.HasValue)
            return StreamHistoryDto.FromEntity(history);

        var fileDurationSeconds = await unitOfWork.MediaMetadata.GetFileDurationAsync(history.FileId, ct);
        End(session, request, DateTime.UtcNow, fileDurationSeconds);

        var updated = await unitOfWork.StreamingHistories.CloseSessionAsync(session, userId, ct);

        return StreamHistoryDto.FromEntity(updated);
    }

    public async Task RecordListensAsync(
        IReadOnlyCollection<FinishedListen> listens,
        Guid userId,
        CancellationToken ct = default)
    {
        LogRecordingListens(listens.Count, userId);

        foreach (var ofFile in listens.GroupBy(l => l.FileId))
        {
            if (!await OwnsFileAsync(ofFile.Key, userId, ct))
            {
                LogListensOfMissingFileSkipped(ofFile.Count(), ofFile.Key, userId);
                continue;
            }

            // A file whose details were never read is still one that was listened to.
            var metadata = await unitOfWork.MediaMetadata.FirstOrDefaultAsync(m => m.FileId == ofFile.Key, ct);

            foreach (var listen in ofFile)
                await RecordListenAsync(listen, metadata?.Duration ?? 0, userId, ct);
        }
    }

    private async Task RecordListenAsync(
        FinishedListen listen,
        double fileDurationSeconds,
        Guid userId,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var startedAt = listen.StartedAt.UtcDateTime;
        var endedAt = listen.EndedAt.UtcDateTime;

        if (endedAt > now.AddMinutes(StreamingConstants.ClientClockToleranceMinutes))
        {
            LogFutureListenSkipped(listen.Id, endedAt, userId);
            return;
        }

        // A clock a little ahead still must not leave times in the future behind.
        if (endedAt > now)
            endedAt = now;
        if (startedAt > endedAt)
            startedAt = endedAt;

        var session = await unitOfWork.StreamingHistories.AddSessionOnceAsync(userId, listen.FileId, new StreamSession
        {
            Id = listen.Id,
            StartPositionSeconds = listen.StartPositionSeconds,
            StartedAt = startedAt,
        }, ct);

        if (session is null)
        {
            LogListenWithTakenIdSkipped(listen.Id, userId);
            return;
        }

        if (session.EndedAt.HasValue)
            return;

        End(session, new CloseSessionRequest
        {
            EndPositionSeconds = listen.EndPositionSeconds,
            ListenedSeconds = listen.ListenedSeconds,
            PlaybackFinished = listen.PlaybackFinished,
        }, endedAt, fileDurationSeconds);

        await unitOfWork.StreamingHistories.CloseSessionAsync(session, userId, ct);
    }

    // History pages show the file's title, artist and album, so only its owner may stream it.
    // ExistsAsync already skips trashed files.
    private Task<bool> OwnsFileAsync(Guid fileId, Guid userId, CancellationToken ct) =>
        unitOfWork.Files.ExistsAsync(f => f.Id == fileId && f.OwnerId == userId, ct);

    private static void End(
        StreamSession session,
        CloseSessionRequest request,
        DateTime endedAt,
        double fileDurationSeconds)
    {
        session.EndPositionSeconds = request.EndPositionSeconds;
        session.ListenedSeconds = request.ListenedSeconds;
        session.EndedAt = endedAt;
        session.IsQualifiedPlay = ListeningPlayQualification.IsQualified(request.ListenedSeconds, fileDurationSeconds);
        session.PlaybackFinished = HasFinished(request, fileDurationSeconds);
    }

    private static bool HasFinished(CloseSessionRequest request, double durationSeconds)
    {
        if (!request.PlaybackFinished || request.ListenedSeconds <= 0) return false;

        if (!double.IsFinite(durationSeconds) || durationSeconds <= 0) return true;

        return request.EndPositionSeconds >= durationSeconds - StreamingConstants.FinishPositionToleranceSeconds;
    }
}
