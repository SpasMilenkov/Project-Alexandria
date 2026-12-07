using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Microsoft.EntityFrameworkCore;

namespace Alexandria.Repositories.Copying;

/// <summary>
/// Gives each copy the rows the workers already produced for its source: tags, previews,
/// metadata, enrichments and a finished transcode. They point at the same stored objects, so a
/// copy plays and previews at once instead of queueing the same work again. Rows are only
/// added; the caller's save writes them with the copies.
/// </summary>
internal static class DerivedDataCloner
{
    // A lyrics lookup still running belongs to the source's job, and its clone would never be
    // picked up, so only settled lookups come along
    private static readonly JobStatus[] SettledLyricsStatuses =
        [JobStatus.Ready, JobStatus.Failed, JobStatus.Cancelled];

    public static async Task AddClonesAsync(AlexandriaDbContext context, IReadOnlyList<ClonedFile> clones,
        Guid userId, CancellationToken ct)
    {
        if (clones.Count == 0) return;

        // A file copied twice in one request has two clones, so these are lookups, not maps
        var byFile = clones.ToLookup(c => c.SourceFileId);
        var byVersion = clones.ToLookup(c => c.SourceVersionId);
        var fileIds = byFile.Select(g => g.Key).ToList();
        var versionIds = byVersion.Select(g => g.Key).ToList();

        await AddTagsAsync(context, byFile, fileIds, ct);
        await AddPreviewsAsync(context, byVersion, versionIds, ct);
        await AddCaptureMetadataAsync(context, byVersion, versionIds, ct);
        await AddDocumentMetadataAsync(context, byVersion, versionIds, ct);
        await AddMediaMetadataAsync(context, byFile, fileIds, ct);
        await AddEnrichmentsAsync(context, byFile, fileIds, ct);
        await AddTranscodesAsync(context, byVersion, versionIds, userId, ct);
    }

    // Every source comes along, tombstones included. Auto tags rest on the enrichment cloned
    // below, which the auto-tag sweep treats as done, so a dropped one would never come back.
    // Genre tags from the file's own metadata would only return when the media worker restarts.
    // A tombstone keeps a tag the user removed from the source off the copy too.
    private static async Task AddTagsAsync(AlexandriaDbContext context, ILookup<Guid, ClonedFile> byFile,
        List<Guid> fileIds, CancellationToken ct)
    {
        var rows = await context.FileTags
            .AsNoTracking()
            .Where(t => fileIds.Contains(t.FileId))
            .ToListAsync(ct);

        foreach (var row in rows)
        {
            foreach (var clone in byFile[row.FileId])
            {
                var copy = Duplicate(context, row);
                copy.Id = Guid.NewGuid();
                copy.FileId = clone.FileId;
                context.FileTags.Add(copy);
            }
        }
    }

    private static async Task AddPreviewsAsync(AlexandriaDbContext context, ILookup<Guid, ClonedFile> byVersion,
        List<Guid> versionIds, CancellationToken ct)
    {
        // Manual covers come along too: removing or replacing one only deletes its object once
        // no row points at it any more
        var rows = await context.Previews
            .AsNoTracking()
            .Where(p => versionIds.Contains(p.VersionId) && p.DeletedAt == null)
            .ToListAsync(ct);

        foreach (var row in rows)
        {
            foreach (var clone in byVersion[row.VersionId])
            {
                var copy = Duplicate(context, row);
                copy.Id = Guid.NewGuid();
                copy.VersionId = clone.VersionId;
                context.Previews.Add(copy);
            }
        }
    }

    private static async Task AddCaptureMetadataAsync(AlexandriaDbContext context,
        ILookup<Guid, ClonedFile> byVersion, List<Guid> versionIds, CancellationToken ct)
    {
        // Its insert trigger also sets the copy's place on the photo timeline
        var rows = await context.CaptureMetadata
            .AsNoTracking()
            .Where(m => versionIds.Contains(m.FileVersionId) && m.DeletedAt == null)
            .ToListAsync(ct);

        foreach (var row in rows)
        {
            foreach (var clone in byVersion[row.FileVersionId])
            {
                var copy = Duplicate(context, row);
                copy.Id = Guid.NewGuid();
                copy.FileVersionId = clone.VersionId;
                context.CaptureMetadata.Add(copy);
            }
        }
    }

    private static async Task AddDocumentMetadataAsync(AlexandriaDbContext context,
        ILookup<Guid, ClonedFile> byVersion, List<Guid> versionIds, CancellationToken ct)
    {
        var rows = await context.DocumentMetadata
            .AsNoTracking()
            .Where(m => versionIds.Contains(m.FileVersionId) && m.DeletedAt == null)
            .ToListAsync(ct);

        foreach (var row in rows)
        {
            foreach (var clone in byVersion[row.FileVersionId])
            {
                var copy = Duplicate(context, row);
                copy.Id = Guid.NewGuid();
                copy.FileVersionId = clone.VersionId;
                context.DocumentMetadata.Add(copy);
            }
        }
    }

    private static async Task AddMediaMetadataAsync(AlexandriaDbContext context, ILookup<Guid, ClonedFile> byFile,
        List<Guid> fileIds, CancellationToken ct)
    {
        var rows = await context.MediaMetadata
            .AsNoTracking()
            .Where(m => fileIds.Contains(m.FileId) && m.DeletedAt == null)
            .ToListAsync(ct);

        foreach (var row in rows)
        {
            foreach (var clone in byFile[row.FileId])
            {
                var copy = Duplicate(context, row);
                copy.Id = Guid.NewGuid();
                copy.FileId = clone.FileId;
                context.MediaMetadata.Add(copy);
            }
        }
    }

    private static async Task AddEnrichmentsAsync(AlexandriaDbContext context, ILookup<Guid, ClonedFile> byFile,
        List<Guid> fileIds, CancellationToken ct)
    {
        var rows = await context.FileEnrichments
            .AsNoTracking()
            .Where(e => fileIds.Contains(e.FileId) && e.DeletedAt == null)
            .ToListAsync(ct);

        foreach (var row in rows)
        {
            foreach (var clone in byFile[row.FileId])
            {
                var copy = Duplicate(context, row);
                copy.Id = Guid.NewGuid();
                copy.FileId = clone.FileId;
                context.FileEnrichments.Add(copy);
            }
        }
    }

    /// <summary>
    /// A ready transcode comes along with its job, representations and lyrics, still playing from
    /// the source's segments. The cloned jobs keep the source's timestamps but no start time:
    /// nothing ran for them, so they stay out of the duration stats.
    /// </summary>
    private static async Task AddTranscodesAsync(AlexandriaDbContext context, ILookup<Guid, ClonedFile> byVersion,
        List<Guid> versionIds, Guid userId, CancellationToken ct)
    {
        var transcodes = await context.TranspilationJobs
            .AsNoTracking()
            .Where(t => versionIds.Contains(t.VersionId) && t.DeletedAt == null && t.SegmentPrefix != null
                        && t.Job.DeletedAt == null && t.Job.Status == JobStatus.Ready)
            .ToListAsync(ct);

        if (transcodes.Count == 0) return;

        var transcodeIds = transcodes.Select(t => t.Id).ToList();

        var representations = (await context.StreamingRepresentations
                .AsNoTracking()
                .Where(r => transcodeIds.Contains(r.TranspilationId) && r.DeletedAt == null)
                .ToListAsync(ct))
            .ToLookup(r => r.TranspilationId);

        var lyrics = await context.TrackLyrics
            .AsNoTracking()
            .Where(l => transcodeIds.Contains(l.TranspilationJobId) && l.DeletedAt == null
                                                                    && l.Job.DeletedAt == null &&
                                                                    SettledLyricsStatuses.Contains(l.Job.Status))
            .ToDictionaryAsync(l => l.TranspilationJobId, ct);

        var jobIds = transcodes.Select(t => t.JobId).Concat(lyrics.Values.Select(l => l.JobId)).ToList();
        var jobs = await context.Jobs
            .AsNoTracking()
            .Where(j => jobIds.Contains(j.Id))
            .ToDictionaryAsync(j => j.Id, ct);

        foreach (var transcode in transcodes)
        {
            foreach (var clone in byVersion[transcode.VersionId])
            {
                var job = CloneJob(context, jobs[transcode.JobId], userId);

                var copy = Duplicate(context, transcode);
                copy.Id = Guid.NewGuid();
                copy.VersionId = clone.VersionId;
                copy.JobId = job.Id;
                copy.UserId = userId;
                copy.LyricsId = null;
                context.TranspilationJobs.Add(copy);

                foreach (var representation in representations[transcode.Id])
                {
                    var representationCopy = Duplicate(context, representation);
                    representationCopy.Id = Guid.NewGuid();
                    representationCopy.TranspilationId = copy.Id;
                    context.StreamingRepresentations.Add(representationCopy);
                }

                if (!lyrics.TryGetValue(transcode.Id, out var trackLyrics)) continue;

                var lyricsJob = CloneJob(context, jobs[trackLyrics.JobId], userId);

                var lyricsCopy = Duplicate(context, trackLyrics);
                lyricsCopy.Id = Guid.NewGuid();
                lyricsCopy.TranspilationJobId = copy.Id;
                lyricsCopy.JobId = lyricsJob.Id;
                context.TrackLyrics.Add(lyricsCopy);

                if (transcode.LyricsId is not null)
                    copy.LyricsId = lyricsCopy.Id;
            }
        }
    }

    private static Job CloneJob(AlexandriaDbContext context, Job source, Guid userId)
    {
        var job = Duplicate(context, source);
        job.Id = Guid.NewGuid();
        job.UserId = userId;
        job.StartedAt = null;
        context.Jobs.Add(job);

        return job;
    }

    // Every mapped column is carried over, so a column added later is copied without a change
    // here. Navigations are left empty; the caller sets the new ids and foreign keys.
    private static T Duplicate<T>(AlexandriaDbContext context, T row) where T : class
        => (T)context.Entry(row).CurrentValues.ToObject();
}