using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;

namespace Alexandria.Repositories.Copying;

/// <summary>
/// Keeps transcodes that came with a copied file out of the monitoring numbers, which count
/// encoding work. A copy's transcode is cloned already finished, so its job is Ready without a
/// start time, while a worker stamps one on every job it claims. Requeueing a copy to add
/// rungs makes it real work again, and it counts from then on.
/// </summary>
internal static class CopiedTranscodeFilters
{
    public static IQueryable<TranspilationJob> WithoutCopies(this IQueryable<TranspilationJob> transcodes) =>
        transcodes.Where(t => t.Job.StartedAt != null || t.Job.Status != JobStatus.Ready);

    // Lyrics jobs can't be told apart this way: manual uploads also finish without starting.
    // A copy's lyrics are recognised by the transcode they hang off instead.
    public static IQueryable<TrackLyrics> WithoutCopies(this IQueryable<TrackLyrics> lyrics) =>
        lyrics.Where(l =>
            l.TranspilationJob!.Job.StartedAt != null || l.TranspilationJob.Job.Status != JobStatus.Ready);

    public static IQueryable<Job> WithoutCopiedTranscodes(this IQueryable<Job> jobs) =>
        jobs.Where(j => j.Type != JobType.Transpilation || j.StartedAt != null || j.Status != JobStatus.Ready);
}