using Alexandria.Data;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.TranspilationStats;
using Alexandria.Repositories;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Directory = Alexandria.Data.Models.Directory;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Tests.Integration.Storage;

/// <summary>
/// A copy gets the rows the workers already made for its source, pointing at the same stored
/// objects, so nothing is generated or encoded again.
/// </summary>
[Collection("Database")]
public class CopyDerivedDataTests(DatabaseFixture fixture) : IAsyncLifetime
{
    private readonly Guid _userId = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var db = fixture.CreateDbContext();
        db.Users.Add(new UserBuilder().WithId(_userId).Build());
        await db.SaveChangesAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await fixture.ResetAsync();
    }

    [Fact]
    public async Task CopyFiles_readyTrack_copyPlaysFromTheSourceSegmentsWithItsLyricsAndPreviews()
    {
        var destination = await SeedDirectoryAsync("Destination");
        StreamableFileSeed seed;

        await using (var db = fixture.CreateDbContext())
        {
            seed = await StreamingSeedHelper.SeedStreamableFileAsync(
                db, _userId, "song.mp3", DateTime.UtcNow, durationSeconds: 180, ct: Ct);
            await StreamingSeedHelper.SeedLyricsAsync(db, _userId, seed.JobId, "la la la", ct: Ct);

            db.Previews.Add(Preview(seed.VersionId, PreviewKind.Preview, "previews/hash"));
            db.Previews.Add(Preview(seed.VersionId, PreviewKind.Thumbnail, "track-covers/custom", isManual: true));
            db.FileEnrichments.Add(new FileEnrichment
            {
                Id = Guid.NewGuid(),
                FileId = seed.FileId,
                Analyzer = "essentia-genre",
                Version = "v1",
                PayloadJson = "{}",
                CreatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync(Ct);
        }

        var copyId = await CopyAsync(seed.FileId, destination.Id);

        await using var read = fixture.CreateDbContext();
        var copy = await read.Files.SingleAsync(f => f.Id == copyId, Ct);
        var copyVersionId = copy.CurrentVersionId!.Value;

        var source = await read.TranspilationJobs.Include(t => t.Job).SingleAsync(t => t.Id == seed.JobId, Ct);
        var transcode = await read.TranspilationJobs
            .Include(t => t.Job)
            .Include(t => t.Representations)
            .SingleAsync(t => t.VersionId == copyVersionId, Ct);

        transcode.SegmentPrefix.Should().Be(source.SegmentPrefix);
        transcode.Job.Status.Should().Be(JobStatus.Ready);
        transcode.Job.StartedAt.Should().BeNull();
        transcode.Job.CompletedAt.Should().Be(source.Job.CompletedAt);
        transcode.Representations.Should().ContainSingle();

        var lyrics = await read.TrackLyrics.SingleAsync(l => l.TranspilationJobId == transcode.Id, Ct);
        lyrics.PlainLyrics.Should().Be("la la la");

        var previews = await read.Previews.Where(p => p.VersionId == copyVersionId).ToListAsync(Ct);
        previews.Select(p => p.ObjectKey).Should().BeEquivalentTo("previews/hash", "track-covers/custom");
        previews.Single(p => p.Kind == PreviewKind.Thumbnail).IsManual.Should().BeTrue();

        (await read.MediaMetadata.SingleAsync(m => m.FileId == copyId, Ct)).Duration.Should().Be(180);
        (await read.FileEnrichments.CountAsync(e => e.FileId == copyId, Ct)).Should().Be(1);
    }

    [Fact]
    public async Task CopyFiles_transcodeStillRunning_isLeftBehind()
    {
        var destination = await SeedDirectoryAsync("Destination");
        StreamableFileSeed seed;

        await using (var db = fixture.CreateDbContext())
        {
            seed = await StreamingSeedHelper.SeedStreamableFileAsync(
                db, _userId, "song.mp3", DateTime.UtcNow, durationSeconds: 180, ct: Ct);

            var transcode = await db.TranspilationJobs.Include(t => t.Job).SingleAsync(t => t.Id == seed.JobId, Ct);
            transcode.Job.Status = JobStatus.Processing;
            await db.SaveChangesAsync(Ct);
        }

        var copyId = await CopyAsync(seed.FileId, destination.Id);

        await using var read = fixture.CreateDbContext();
        var copyVersionId = (await read.Files.SingleAsync(f => f.Id == copyId, Ct)).CurrentVersionId;

        (await read.TranspilationJobs.AnyAsync(t => t.VersionId == copyVersionId, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task CopyFiles_photo_copyKeepsItsCaptureDataAndPlaceOnTheTimeline()
    {
        var destination = await SeedDirectoryAsync("Destination");
        var capturedAt = new DateTime(2024, 7, 14, 18, 30, 0, DateTimeKind.Utc);
        var photo = await SeedPhotoAsync(capturedAt);

        var copyId = await CopyAsync(photo.Id, destination.Id);

        await using var read = fixture.CreateDbContext();
        var copy = await read.Files.SingleAsync(f => f.Id == copyId, Ct);
        var capture = await read.CaptureMetadata.SingleAsync(m => m.FileVersionId == copy.CurrentVersionId, Ct);

        capture.CapturedAt.Should().Be(capturedAt);
        capture.CameraModel.Should().Be("X100V");
        copy.GalleryDate.Should().Be(capturedAt);
    }

    [Fact]
    public async Task CopyFiles_clonedTranscodeAndLyrics_stayOutOfTheMonitoringNumbers()
    {
        var destination = await SeedDirectoryAsync("Destination");
        StreamableFileSeed seed;

        await using (var db = fixture.CreateDbContext())
        {
            seed = await StreamingSeedHelper.SeedStreamableFileAsync(
                db, _userId, "song.mp3", DateTime.UtcNow, durationSeconds: 180, ct: Ct);
            await StreamingSeedHelper.SeedLyricsAsync(db, _userId, seed.JobId, "la la la", ct: Ct);

            // The seed skips the claim, which is what stamps a real run's start time
            var job = await db.TranspilationJobs.Where(t => t.Id == seed.JobId).Select(t => t.Job).SingleAsync(Ct);
            job.StartedAt = DateTime.UtcNow.AddMinutes(-5);
            await db.SaveChangesAsync(Ct);
        }

        await CopyAsync(seed.FileId, destination.Id);

        var from = DateTime.UtcNow.AddDays(-1);
        var to = DateTime.UtcNow.AddDays(1);
        await using var read = fixture.CreateDbContext();

        (await read.TranspilationJobs.CountAsync(Ct)).Should().Be(2);

        var statusCounts = await new JobRepository(read).GetStatusCountsAsync(JobType.Transpilation, Ct);
        statusCounts.Should().ContainSingle().Which.Should().Be(new JobStatusCount(JobStatus.Ready, 1));

        // The copy finishes without ever starting, so a start time marks the original
        (await new TranspilationJobRepository(read).GetTimingsTouchingWindowAsync(from, to, Ct))
            .Should().ContainSingle().Which.StartedAt.Should().NotBeNull();

        var lyrics = new TrackLyricsRepository(read);
        (await lyrics.GetStatusCountsAsync(Ct)).Sum(c => c.Count).Should().Be(1);
        (await lyrics.GetCreatedBetweenAsync(from, to, Ct)).Should().ContainSingle();
    }

    private async Task<Guid> CopyAsync(Guid fileId, Guid destinationId)
    {
        await using var db = fixture.CreateDbContext();

        var copies = await new FileRepository(db, new TransactionLocks(db))
            .CopyFilesAsync([fileId], destinationId, _userId, Ct);

        return copies.Ids.Single();
    }

    private static Preview Preview(Guid versionId, PreviewKind kind, string objectKey, bool isManual = false) => new()
    {
        Id = Guid.NewGuid(),
        MimeType = "image/jpeg",
        Size = 10,
        Kind = kind,
        VersionId = versionId,
        ObjectKey = objectKey,
        IsManual = isManual,
        CreatedAt = DateTime.UtcNow,
    };

    private async Task<Directory> SeedDirectoryAsync(string name)
    {
        await using var db = fixture.CreateDbContext();
        var directory = new DirectoryBuilder().WithOwner(_userId).WithName(name).Build();

        db.Directories.Add(directory);
        await db.SaveChangesAsync(Ct);

        return directory;
    }

    private async Task<File> SeedPhotoAsync(DateTime capturedAt)
    {
        await using var db = fixture.CreateDbContext();

        var content = new ContentObjectBuilder().Build();
        var version = new FileVersionBuilder()
            .WithContentObject(content)
            .WithCreatedBy(_userId)
            .WithMimeType("image/jpeg")
            .Build();
        var file = new FileBuilder()
            .WithOwner(_userId)
            .WithName("beach.jpg")
            .WithMimeType("image/jpeg")
            .Build();

        version.File = file;
        db.AddRange(content, version, file);
        await db.SaveChangesAsync(Ct);

        file.CurrentVersionId = version.Id;
        db.CaptureMetadata.Add(new CaptureMetadata
        {
            Id = Guid.NewGuid(),
            FileVersionId = version.Id,
            CapturedAt = capturedAt,
            CameraModel = "X100V",
            RawJson = "{}",
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(Ct);

        return file;
    }
}