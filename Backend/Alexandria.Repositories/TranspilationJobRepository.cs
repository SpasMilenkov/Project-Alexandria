using System.Linq.Expressions;
using Alexandria.Common.Repositories;
using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;
using Alexandria.Dto.Files.Streaming;
using Alexandria.Dto.Files.Streaming.Lyrics;
using Alexandria.Dto.Files.Streaming.Playlist;
using Alexandria.Dto.Stats;
using Alexandria.Repositories.Copying;
using Microsoft.EntityFrameworkCore;

namespace Alexandria.Repositories;

public class TranspilationJobRepository(AlexandriaDbContext context) : ITranspilationJobRepository
{
    private readonly DbSet<TranspilationJob> _jobs = context.TranspilationJobs;

    public async Task<TrackFileRef?> GetTrackFileAsync(Guid transpilationJobId, CancellationToken ct = default)
    {
        return await _jobs
            .AsNoTracking()
            .Where(t => t.Id == transpilationJobId)
            .Select(t => new TrackFileRef(t.VersionId, t.FileVersion.FileId, t.FileVersion.File.Name))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<TranspilationJob?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await _jobs
            .Include(j => j.Job)
            .FirstOrDefaultAsync(j => j.Id == id, ct);

    public async Task<TranspilationJob?> GetByJobIdAsync(Guid jobId, CancellationToken ct = default)
        => await _jobs.FirstOrDefaultAsync(j => j.JobId == jobId, ct);

    public async Task<IReadOnlyList<string>> GetSegmentPrefixesOfContentAsync(
        Guid contentObjectId, CancellationToken ct = default)
        => await _jobs
            .Where(j => j.FileVersion.ContentObjectId == contentObjectId
                        && !string.IsNullOrEmpty(j.SegmentPrefix)
                        && !_jobs.Any(other => other.SegmentPrefix == j.SegmentPrefix
                                               && other.FileVersion.ContentObjectId != contentObjectId))
            .Select(j => j.SegmentPrefix!)
            .Distinct()
            .ToListAsync(ct);

    // Deleted rows count too: losing segments a restored row expects is worse than keeping
    // a few that nothing plays any more
    public async Task<bool> IsSegmentPrefixUsedByOthersAsync(string segmentPrefix, Guid transpilationJobId,
        CancellationToken ct = default)
        => await _jobs
            .AsNoTracking()
            .AnyAsync(j => j.SegmentPrefix == segmentPrefix && j.Id != transpilationJobId, ct);

    public async Task<TranspilationJob?> FirstOrDefaultAsync(
        Expression<Func<TranspilationJob, bool>> predicate,
        CancellationToken ct = default)
        => await _jobs
            .Include(j => j.Job)
            .FirstOrDefaultAsync(predicate, ct);

    public async Task<IEnumerable<TranspilationJob>> FindAsync(
        Expression<Func<TranspilationJob, bool>> predicate,
        CancellationToken ct = default)
        => await _jobs
            .Include(j => j.Job)
            .Where(predicate)
            .ToListAsync(ct);

    public async Task<TranspilationJob> AddAsync(TranspilationJob entity, CancellationToken ct = default)
    {
        var result = await _jobs.AddAsync(entity, ct);
        await context.SaveChangesAsync(ct);
        return result.Entity;
    }

    public async Task<IEnumerable<TranspilationJob>> AddRangeAsync(
        IEnumerable<TranspilationJob> entities,
        CancellationToken ct = default)
    {
        var list = entities.ToList();
        await _jobs.AddRangeAsync(list, ct);
        await context.SaveChangesAsync(ct);
        return list;
    }

    public void Update(TranspilationJob entity) => _jobs.Update(entity);

    public void Remove(TranspilationJob entity) => _jobs.Remove(entity);

    public void RemoveRange(IEnumerable<TranspilationJob> entities) => _jobs.RemoveRange(entities);

    public async Task<int> CountAsync(
        Expression<Func<TranspilationJob, bool>>? predicate = null,
        CancellationToken ct = default)
    {
        var q = _jobs.AsQueryable();
        if (predicate is not null)
            q = q.Where(predicate);
        return await q.CountAsync(ct);
    }

    public async Task<bool> ExistsAsync(
        Expression<Func<TranspilationJob, bool>> predicate,
        CancellationToken ct = default)
        => await _jobs.AnyAsync(predicate, ct);

    public async Task<TranspilationJob?> GetByVersionId(Guid versionId, Guid userId, CancellationToken ct = default)
        => await _jobs
            .Include(j => j.Job)
            .FirstOrDefaultAsync(j => j.VersionId == versionId && j.UserId == userId, ct);

    public async Task<PaginatedResult<TranspilationJobWithDetailsDto>> GetWithDetailsAsync(
        TranspilationJobQuery query,
        CancellationToken ct = default)
    {
        var q = ApplyFilters(query);

        var totalCount = await q.CountAsync(ct);

        var items = await q
            .AsNoTracking()
            .OrderByDescending(j => j.CreatedAt)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(j => new TranspilationJobWithDetailsDto
            {
                Id = j.Id,
                VersionId = j.VersionId,
                Status = j.Job.Status,
                IsVideo = j.IsVideo,
                FileName = j.FileVersion.File.Name,
                VersionNumber = j.FileVersion.VersionNumber,
                ProgressPercent = j.Job.ProgressPercent,
                RetryCount = j.Job.RetryCount,
                ErrorDetail = j.Job.ErrorDetail,
                StartedAt = j.Job.StartedAt,
                CompletedAt = j.Job.CompletedAt,
                CreatedAt = j.CreatedAt,
                AudioRungs = j.AudioRungs,
                VideoRungs = j.VideoRungs,
                Representations = j.Representations
                    .Where(r => r.DeletedAt == null)
                    .Select(r => new StreamingRepresentationDto()
                    {
                        Id = r.Id,
                        JobId = r.TranspilationId,
                        Codec = r.Codec,
                        Width = r.Width,
                        Height = r.Height,
                        BitrateKbps = r.BitrateKbps,
                        Status = r.Status,
                        CompletedAt = r.CompletedAt
                    })
                    .ToList()
            }).ToListAsync(ct);

        return new PaginatedResult<TranspilationJobWithDetailsDto>
        {
            Items = items,
            TotalCount = totalCount,
            CurrentPage = query.Page,
            PageSize = query.PageSize,
            TotalPages = (int)Math.Ceiling(totalCount / (double)query.PageSize)
        };
    }

    public async Task<TranspilationJob?> GetActiveJobForVersionAsync(
        Guid versionId,
        CancellationToken ct = default)
        => await _jobs
            .AsNoTracking()
            .Include(j => j.Job)
            .FirstOrDefaultAsync(j =>
                j.VersionId == versionId &&
                (j.Job.Status == JobStatus.Queued || j.Job.Status == JobStatus.Processing), ct);

    // Status/RetryCount/CompletedAt live on the related Job row, so these predicates go through
    // j.Job. EF translates that into a join, which is fine for a listing query that returns a
    // merged DTO rather than a hot-path status check.
    private IQueryable<TranspilationJob> ApplyFilters(TranspilationJobQuery query)
    {
        var q = _jobs.AsQueryable();

        if (!query.IsSystem)
            q = q.Where(j => j.UserId == query.UserId);

        if (query.Status.HasValue)
            q = q.Where(j => j.Job.Status == query.Status.Value);

        if (query.IsVideo.HasValue)
            q = q.Where(j => j.IsVideo == query.IsVideo.Value);

        if (query.VersionId.HasValue)
            q = q.Where(j => j.VersionId == query.VersionId.Value);

        if (query.CreatedAfter.HasValue)
            q = q.Where(j => j.CreatedAt >= query.CreatedAfter.Value);

        if (query.CreatedBefore.HasValue)
            q = q.Where(j => j.CreatedAt <= query.CreatedBefore.Value);

        if (query.CompletedAfter.HasValue)
            q = q.Where(j => j.Job.CompletedAt >= query.CompletedAfter.Value);

        if (query.CompletedBefore.HasValue)
            q = q.Where(j => j.Job.CompletedAt <= query.CompletedBefore.Value);

        if (query.MinRetryCount.HasValue)
            q = q.Where(j => j.Job.RetryCount >= query.MinRetryCount.Value);

        return q;
    }

    // Rungs and segment prefix are transpilation-specific and stay here, keyed by
    // TranspilationJob.Id. Status/progress/retry/error live on Job now - see JobRepository.
    public async Task UpdateDetailsAsync(
        Guid transpilationJobId,
        string? segmentPrefix = null,
        AudioRung[]? audioRungs = null,
        VideoRung[]? videoRungs = null,
        CancellationToken ct = default)
        => await _jobs
            .Where(j => j.Id == transpilationJobId)
            .ExecuteUpdateAsync(s => s
                    .SetProperty(j => j.AudioRungs, j => audioRungs ?? j.AudioRungs)
                    .SetProperty(j => j.VideoRungs, j => videoRungs ?? j.VideoRungs)
                    .SetProperty(j => j.SegmentPrefix, j => segmentPrefix ?? j.SegmentPrefix),
                ct);

    public async Task<IReadOnlyList<JobTimingRow>> GetTimingsTouchingWindowAsync(
        DateTime from, DateTime to, CancellationToken ct = default)
    {
        return await _jobs
            .AsNoTracking()
            .WithoutCopies()
            .Where(j => (j.CreatedAt >= from && j.CreatedAt < to)
                        || (j.Job.CompletedAt != null
                            && j.Job.CompletedAt >= from && j.Job.CompletedAt < to))
            .Select(j => new JobTimingRow(j.Job.Status, j.CreatedAt, j.Job.StartedAt, j.Job.CompletedAt))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ResolvableTranscodeRow>> GetResolvableJobsAsync(
        Guid ownerId, CancellationToken ct = default)
    {
        return await _jobs
            .AsNoTracking()
            .Where(j => j.UserId == ownerId
                        && j.DeletedAt == null
                        && j.Job.DeletedAt == null
                        && j.FileVersion.DeletedAt == null
                        && j.FileVersion.File.DeletedAt == null
                        && j.FileVersion.File.OwnerId == ownerId
                        && (j.Job.Status == JobStatus.Queued
                            || j.Job.Status == JobStatus.Processing
                            || (j.Job.Status == JobStatus.Ready
                                && j.Representations.Any(r =>
                                    r.DeletedAt == null
                                    && r.Status == RepresentationStatus.Ready))))
            .Select(j => new ResolvableTranscodeRow(
                j.Id,
                j.FileVersion.FileId,
                j.VersionId,
                j.Job.CompletedAt,
                j.FileVersion.File.CurrentVersionId,
                j.Job.Status != JobStatus.Ready))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PlaylistSongRow>> GetPlaylistSongRowsAsync(
        Guid ownerId, IReadOnlyCollection<Guid> fileIds, IReadOnlyCollection<Guid> directoryIds,
        CancellationToken ct = default)
    {
        var playable = StreamingSourceQueries.ViableJobs(context, ownerId, false);

        return await context.Files
            .AsNoTracking()
            .Where(f => f.OwnerId == ownerId
                        && f.DeletedAt == null
                        && EF.Functions.ILike(f.MimeType, "audio/%")
                        && (fileIds.Contains(f.Id)
                            || (f.DirectoryId.HasValue && directoryIds.Contains(f.DirectoryId.Value))))
            .Select(f => new PlaylistSongRow
            {
                FileId = f.Id,
                FileName = f.Name,
                DirectoryId = f.DirectoryId,
                CurrentVersionId = f.CurrentVersionId,
                Transcodes = playable
                    .Where(j => j.FileVersion.FileId == f.Id && j.FileVersion.DeletedAt == null)
                    .Select(j => new PlaylistJobCandidate(j.Id, j.VersionId, j.Job.CompletedAt))
                    .ToList(),
            })
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<TranscodeBackfillCandidate>> GetTranscodeBackfillCandidatesAsync(
        IReadOnlyCollection<Guid> directoryIds, DateTime predatingCutoff, IReadOnlyCollection<Guid>? fileIds,
        CancellationToken ct = default)
    {
        if (directoryIds.Count == 0) return [];

        var files = context.Files.AsNoTracking();
        if (fileIds is not null) files = files.Where(f => fileIds.Contains(f.Id));

        // Every video and audio alias starts with one of these prefixes, so this coarse cut only
        // keeps documents and images out of the sweep; the exact group match stays in the service.
        return await files
            .Where(f => f.DeletedAt == null
                        && f.CreatedAt < predatingCutoff
                        && f.CurrentVersionId != null
                        // Job creation refuses a version without live content, so it never enters the sweep
                        && f.CurrentVersion.ContentObject.OrphanedAt == null
                        && f.CurrentVersion.ContentObject.DeletedAt == null
                        // Uploads leave client-encrypted files out of dispatch too: the encoder
                        // would only see ciphertext
                        && !f.CurrentVersion.IsEncrypted
                        && f.DirectoryId.HasValue
                        && directoryIds.Contains(f.DirectoryId.Value)
                        && (EF.Functions.ILike(f.MimeType, "video/%") || EF.Functions.ILike(f.MimeType, "audio/%")))
            .Select(f => new TranscodeBackfillCandidate
            {
                FileId = f.Id,
                VersionId = f.CurrentVersionId!.Value,
                OwnerId = f.OwnerId,
                MimeType = f.MimeType,
                Transcode = _jobs
                    .Where(j => j.VersionId == f.CurrentVersionId
                                && j.DeletedAt == null
                                && j.Job.DeletedAt == null)
                    .OrderByDescending(j => j.CreatedAt)
                    .Select(j => new ExistingTranscode
                    {
                        TranspilationId = j.Id,
                        UserId = j.UserId,
                        IsVideo = j.IsVideo,
                        Status = j.Job.Status,
                        AudioRungs = j.AudioRungs,
                        VideoRungs = j.VideoRungs,
                    })
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);
    }
}