using System.Linq.Expressions;
using Alexandria.Common.Policies;
using Alexandria.Common.Repositories;
using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Enrichment;
using Microsoft.EntityFrameworkCore;

namespace Alexandria.Repositories;

public class EssentiaBatchFileRepository(AlexandriaDbContext context) : IEssentiaBatchFileRepository
{
    private readonly DbSet<EssentiaBatchFile> _batchFiles = context.EssentiaBatchFiles;

    public async Task<EssentiaBatchFile?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await _batchFiles
            .Include(f => f.Job)
            .FirstOrDefaultAsync(f => f.Id == id, ct);
    }

    public async Task<EssentiaBatchFile?> FirstOrDefaultAsync(
        Expression<Func<EssentiaBatchFile, bool>> predicate,
        CancellationToken ct = default)
    {
        return await _batchFiles
            .Include(f => f.Job)
            .FirstOrDefaultAsync(predicate, ct);
    }

    public async Task<IEnumerable<EssentiaBatchFile>> FindAsync(
        Expression<Func<EssentiaBatchFile, bool>> predicate,
        CancellationToken ct = default)
    {
        return await _batchFiles
            .Include(f => f.Job)
            .Where(predicate).ToListAsync(ct);
    }

    public async Task<EssentiaBatchFile> AddAsync(EssentiaBatchFile entity, CancellationToken ct = default)
    {
        var result = await _batchFiles.AddAsync(entity, ct);
        await context.SaveChangesAsync(ct);
        return result.Entity;
    }

    public async Task<IEnumerable<EssentiaBatchFile>> AddRangeAsync(
        IEnumerable<EssentiaBatchFile> entities,
        CancellationToken ct = default)
    {
        var list = entities.ToList();
        await _batchFiles.AddRangeAsync(list, ct);
        await context.SaveChangesAsync(ct);
        return list;
    }

    public void Update(EssentiaBatchFile entity)
    {
        _batchFiles.Update(entity);
    }

    public void Remove(EssentiaBatchFile entity)
    {
        _batchFiles.Remove(entity);
    }

    public void RemoveRange(IEnumerable<EssentiaBatchFile> entities)
    {
        _batchFiles.RemoveRange(entities);
    }

    public async Task<int> CountAsync(
        Expression<Func<EssentiaBatchFile, bool>>? predicate = null,
        CancellationToken ct = default)
    {
        var q = _batchFiles.AsQueryable();
        if (predicate is not null)
            q = q.Where(predicate);
        return await q.CountAsync(ct);
    }

    public async Task<bool> ExistsAsync(
        Expression<Func<EssentiaBatchFile, bool>> predicate,
        CancellationToken ct = default)
    {
        return await _batchFiles.AnyAsync(predicate, ct);
    }

    public async Task<IEnumerable<EssentiaBatchFile>> GetByBatchAsync(Guid batchId, CancellationToken ct = default)
    {
        return await _batchFiles
            .Include(f => f.Job)
            .Where(f => f.BatchId == batchId && f.DeletedAt == null)
            .ToListAsync(ct);
    }

    public async Task<IEnumerable<Guid>> GetAutoTagBackstopCandidatesAsync(CancellationToken ct = default)
    {
        var succeeded = await _batchFiles
            .Where(f => f.DeletedAt == null
                        && f.Job.Status == JobStatus.Ready
                        && f.File.DeletedAt == null)
            .Select(f => f.FileId)
            .Distinct()
            .ToListAsync(ct);

        if (succeeded.Count == 0) return [];

        // Only analysis sets a confidence, so a row with one was synced even if the tag now counts
        // as the file's own or the user removed it
        var autoTagged = await context.FileTags
            .Where(ft => (ft.Source == TagSource.Auto || ft.Confidence != null)
                         && (ft.Tag.Facet == TagFacet.Genre || ft.Tag.Facet == TagFacet.Mood)
                         && succeeded.Contains(ft.FileId))
            .Select(ft => ft.FileId)
            .Distinct()
            .ToListAsync(ct);

        var autoTaggedSet = autoTagged.ToHashSet();
        return succeeded.Where(id => !autoTaggedSet.Contains(id)).ToList();
    }

    public async Task<bool> HasAttemptInFlightAsync(Guid fileId, CancellationToken ct = default)
    {
        return await _batchFiles
            .AsNoTracking()
            .AnyAsync(f => f.FileId == fileId
                           && f.DeletedAt == null
                           && (f.Job.Status == JobStatus.Queued || f.Job.Status == JobStatus.Processing), ct);
    }

    public async Task<IEnumerable<Guid>> GetAutoTagRetryCandidatesAsync(
        DateTime attemptCutoff,
        int maxFailedAttempts,
        CancellationToken ct = default)
    {
        var retryStatuses = new[]
        {
            JobStatus.Failed
        };

        // A file is a retry candidate when its newest attempt (any outcome) is a failed
        // linked job older than the cutoff, and the file's current version is not
        // client-encrypted. Recency is driven by the linked Job (CompletedAt once
        // terminal, otherwise the attempt row's CreatedAt), since batch-file rows
        // are append-only and never mutated after dispatch. A newer Ready or Queued
        // attempt disqualifies the file entirely.
        return await NewestAttempts()
            .Where(f => retryStatuses.Contains(f.Job.Status)
                        && f.Job.CompletedAt != null
                        && f.Job.CompletedAt < attemptCutoff
                        && f.File.DeletedAt == null
                        && (f.File.CurrentVersion == null || !f.File.CurrentVersion.IsEncrypted)
                        && _batchFiles.Count(other => other.DeletedAt == null
                                                      && other.FileId == f.FileId
                                                      && other.Job.Status == JobStatus.Failed) < maxFailedAttempts)
            .Select(f => f.FileId)
            .Distinct()
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<EnrichmentFailureRow>> GetCurrentFailuresAsync(CancellationToken ct = default)
    {
        var rows = await NewestAttempts()
            .AsNoTracking()
            .Where(f => f.Job.Status == JobStatus.Failed
                        && f.File.DeletedAt == null
                        && (f.File.CurrentVersion == null || !f.File.CurrentVersion.IsEncrypted))
            .Select(f => new EnrichmentFailureRow(
                f.FileId,
                f.JobId,
                f.Batch.Backbone.ToString(),
                f.Job.ErrorDetail,
                _batchFiles.Count(other => other.DeletedAt == null
                                           && other.FileId == f.FileId
                                           && other.Job.Status == JobStatus.Failed),
                f.Job.CompletedAt ?? f.CreatedAt))
            .ToListAsync(ct);

        // Two batches holding the same file can time out in the same sweep, which leaves it with two
        // equally new attempts.
        return rows
            .OrderByDescending(r => r.LastAttemptAt)
            .ThenBy(r => r.JobId)
            .DistinctBy(r => r.FileId)
            .ToList();
    }

    public async Task<bool> IsNewestAttemptAsync(Guid jobId, CancellationToken ct = default)
    {
        return await NewestAttempts().AnyAsync(f => f.JobId == jobId, ct);
    }

    // Every retry adds a row and leaves the earlier ones as they were, so a file's state is its newest
    // attempt. An attempt is dated by when its job finished, or by when it was created until then.
    private IQueryable<EssentiaBatchFile> NewestAttempts() =>
        _batchFiles.Where(f => f.DeletedAt == null
                               && !_batchFiles.Any(other => other.DeletedAt == null
                                                            && other.FileId == f.FileId
                                                            && (other.Job.CompletedAt ?? other.CreatedAt) >
                                                            (f.Job.CompletedAt ?? f.CreatedAt)));

    public async Task<IReadOnlyList<EnrichmentBackfillCandidate>> GetEnrichmentBackfillCandidatesAsync(
        IReadOnlyCollection<Guid> directoryIds,
        DateTime predatingCutoff,
        IReadOnlyCollection<Guid>? fileIds,
        CancellationToken ct = default)
    {
        if (directoryIds.Count == 0) return [];

        var files = context.Files.AsNoTracking();
        if (fileIds is not null) files = files.Where(f => fileIds.Contains(f.Id));

        // Same two-query + in-memory diff shape as the backstop: scoped predating
        // files first, then drop the ones with a successful enrichment job. The scope
        // predicate is single-sourced from the shared backfill helper.
        var scoped = await files
            .Where(EnrichmentBackfill.BuildScopeFilter(directoryIds, predatingCutoff))
            .Select(f => new { f.Id, f.MimeType })
            .ToListAsync(ct);

        if (scoped.Count == 0) return [];

        var candidateIds = scoped.Select(r => r.Id).ToList();

        var readyFileIds = await _batchFiles
            .Where(f => f.DeletedAt == null
                        && f.Job.Status == JobStatus.Ready
                        && f.File.DeletedAt == null
                        && candidateIds.Contains(f.FileId))
            .Select(f => f.FileId)
            .Distinct()
            .ToListAsync(ct);

        var remaining = EnrichmentBackfill
            .RemoveAlreadyEnriched(candidateIds, readyFileIds)
            .ToHashSet();

        return scoped
            .Where(r => remaining.Contains(r.Id))
            .Select(r => new EnrichmentBackfillCandidate(r.Id, r.MimeType))
            .ToList();
    }

    public async Task<IReadOnlyList<EnrichmentQueueDepthDto>> GetQueueDepthAsync(CancellationToken ct = default)
    {
        return await _batchFiles
            .Where(f => f.DeletedAt == null && f.Batch.Status == EssentiaBatchStatus.Dispatched)
            .GroupBy(f => new { Backbone = f.Batch.Backbone.ToString(), Status = f.Job.Status.ToString() })
            .Select(g => new EnrichmentQueueDepthDto
            {
                Backbone = g.Key.Backbone,
                Status = g.Key.Status,
                Count = g.Count()
            })
            .OrderBy(d => d.Backbone)
            .ThenBy(d => d.Status)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<EnrichmentStuckDto>> GetStuckAsync(DateTime olderThan,
        CancellationToken ct = default)
    {
        return await _batchFiles
            .Where(f => f.DeletedAt == null
                        && f.Job.Status == JobStatus.Queued
                        && f.CreatedAt < olderThan
                        && f.Batch.Status == EssentiaBatchStatus.Dispatched
                        && !context.EssentiaBatches.Any(other => other.Backbone == f.Batch.Backbone
                                                                 && other.Status == EssentiaBatchStatus.Completed
                                                                 && other.CompletedAt >= olderThan))
            .Select(f => new EnrichmentStuckDto
            {
                FileId = f.FileId,
                BatchId = f.BatchId,
                Backbone = f.Batch.Backbone.ToString(),
                CreatedAt = f.CreatedAt
            })
            .OrderBy(d => d.CreatedAt)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<EnrichmentFailureRatePointDto>> GetFailureRateAsync(
        DateTime from,
        DateTime to,
        EnrichmentBucket bucket,
        CancellationToken ct = default)
    {
        var datePart = bucket == EnrichmentBucket.Day ? "day" : "hour";

        return await context.Database.SqlQuery<EnrichmentFailureRatePointDto>($"""
                                                                               SELECT date_trunc({datePart}, j."CompletedAt") AS "Bucket",
                                                                                      b."Backbone" AS "Backbone",
                                                                                      COUNT(*) FILTER (WHERE j."Status" = 'Failed')::int AS "Failed",
                                                                                      COUNT(*) FILTER (WHERE j."Status" = 'Ready')::int AS "Succeeded",
                                                                                      COUNT(*)::int AS "Total"
                                                                               FROM "EssentiaBatchFiles" f
                                                                               JOIN "EssentiaBatches" b ON b."Id" = f."BatchId"
                                                                               JOIN "Jobs" j ON j."Id" = f."JobId"
                                                                               WHERE f."DeletedAt" IS NULL
                                                                                 AND j."CompletedAt" >= {from}
                                                                                 AND j."CompletedAt" < {to}
                                                                                 AND (j."Status" = 'Ready' OR j."Status" = 'Failed')
                                                                               GROUP BY 1, 2
                                                                               ORDER BY "Bucket", "Backbone"
                                                                               """)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<EnrichmentDurationDto>> GetDurationAsync(CancellationToken ct = default)
    {
        return await context.Database.SqlQuery<EnrichmentDurationDto>($"""
                                                                       SELECT b."Backbone" AS "Backbone",
                                                                              AVG(EXTRACT(EPOCH FROM (j."CompletedAt" - j."CreatedAt"))::double precision) AS "AverageSeconds",
                                                                              PERCENTILE_CONT(0.5) WITHIN GROUP
                                                                                  (ORDER BY EXTRACT(EPOCH FROM (j."CompletedAt" - j."CreatedAt"))::double precision) AS "MedianSeconds",
                                                                              MAX(EXTRACT(EPOCH FROM (j."CompletedAt" - j."CreatedAt"))::double precision) AS "MaxSeconds"
                                                                       FROM "EssentiaBatchFiles" f
                                                                       JOIN "EssentiaBatches" b ON b."Id" = f."BatchId"
                                                                       JOIN "Jobs" j ON j."Id" = f."JobId"
                                                                       WHERE j."CompletedAt" IS NOT NULL
                                                                       GROUP BY b."Backbone"
                                                                       ORDER BY b."Backbone"
                                                                       """)
            .ToListAsync(ct);
    }
}