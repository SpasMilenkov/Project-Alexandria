using Alexandria.Common.Config;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Repositories;
using Alexandria.Services.Storage.AutoTagging;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace Alexandria.Tests.Integration.Storage;

/// <summary>
/// Which existing tag rows survive is decided by the unique index and the SQL, so these run
/// against a real database.
/// </summary>
[Collection("Database")]
public class EmbeddedGenreTagTests(DatabaseFixture fixture) : IAsyncLifetime
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _electronicId = Guid.NewGuid();
    private readonly Guid _technoId = Guid.NewGuid();
    private readonly Guid _houseId = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var db = fixture.CreateDbContext();
        db.Users.Add(new UserBuilder().WithId(_userId).Build());
        db.Tags.AddRange(
            GenreTag(_electronicId, "Electronic", "Electronic", null),
            GenreTag(_technoId, "Techno", "Electronic---Techno", _electronicId),
            GenreTag(_houseId, "House", "Electronic---House", _electronicId));
        await db.SaveChangesAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await fixture.ResetAsync();
    }

    [Fact]
    public async Task SyncFile_genre_changed_replaces_only_embedded_tags()
    {
        var fileId = await SeedFileAsync("House");
        await RunAsync(sut => sut.SyncFileAsync(fileId, "audio/mpeg", "House", Ct));

        await RunAsync(sut => sut.SyncFileAsync(fileId, "audio/mpeg", "Techno", Ct));

        (await TagsAsync(fileId)).Should().BeEquivalentTo(new Dictionary<Guid, TagSource>
        {
            [_electronicId] = TagSource.FileMetadata,
            [_technoId] = TagSource.FileMetadata,
        });
    }

    [Fact]
    public async Task SyncFile_keeps_user_suppressed_and_analysis_rows()
    {
        var fileId = await SeedFileAsync("Techno",
            (_technoId, TagSource.Suppressed), (_electronicId, TagSource.User), (_houseId, TagSource.Auto));

        await RunAsync(sut => sut.SyncFileAsync(fileId, "audio/mpeg", "Techno", Ct));

        (await TagsAsync(fileId)).Should().BeEquivalentTo(new Dictionary<Guid, TagSource>
        {
            [_technoId] = TagSource.Suppressed,
            [_electronicId] = TagSource.User,
            [_houseId] = TagSource.Auto,
        });
    }

    [Fact]
    public async Task SyncFile_video_or_tagging_off_adds_nothing()
    {
        var fileId = await SeedFileAsync("Techno");

        await RunAsync(sut => sut.SyncFileAsync(fileId, "video/mp4", "Techno", Ct));
        await RunAsync(sut => sut.SyncFileAsync(fileId, "audio/mpeg", "Techno", Ct), autotagging: false);

        (await TagsAsync(fileId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Backfill_tags_matching_audio_once_and_respects_removed_tags()
    {
        var plain = await SeedFileAsync("Techno");
        var removed = await SeedFileAsync("Techno", (_technoId, TagSource.Suppressed));
        var unknown = await SeedFileAsync("Music");
        var video = await SeedFileAsync("Techno", "video/mp4");
        var added = 0;
        var addedAgain = 0;

        await RunAsync(async sut => added = await sut.BackfillAsync(Ct));
        await RunAsync(async sut => addedAgain = await sut.BackfillAsync(Ct));

        added.Should().Be(3);
        addedAgain.Should().Be(0);
        (await TagsAsync(plain)).Keys.Should().BeEquivalentTo([_electronicId, _technoId]);
        (await TagsAsync(removed))[_technoId].Should().Be(TagSource.Suppressed);
        (await TagsAsync(unknown)).Should().BeEmpty();
        (await TagsAsync(video)).Should().BeEmpty();
    }

    [Fact]
    public async Task SyncFile_takes_over_an_analysis_tag_and_gives_it_back_when_the_genre_changes()
    {
        var fileId = await SeedFileAsync("Techno", (_technoId, TagSource.Auto));

        await RunAsync(sut => sut.SyncFileAsync(fileId, "audio/mpeg", "Techno", Ct));
        var taggedTechno = await TagsAsync(fileId);
        await RunAsync(sut => sut.SyncFileAsync(fileId, "audio/mpeg", "House", Ct));

        taggedTechno[_technoId].Should().Be(TagSource.FileMetadata);
        (await TagsAsync(fileId)).Should().BeEquivalentTo(new Dictionary<Guid, TagSource>
        {
            [_electronicId] = TagSource.FileMetadata,
            [_houseId] = TagSource.FileMetadata,
            [_technoId] = TagSource.Auto,
        });
    }

    [Fact]
    public async Task Backfill_takes_over_analysis_tags_and_removes_tags_that_no_longer_match()
    {
        var analyzed = await SeedFileAsync("Techno", (_technoId, TagSource.Auto), (_houseId, TagSource.Auto));
        var outdated = await SeedFileAsync("Techno", (_houseId, TagSource.FileMetadata));
        var ruledOut = await SeedFileAsync("Music", (_houseId, TagSource.FileMetadata));
        var changedAgain = -1;

        await RunAsync(sut => sut.BackfillAsync(Ct));
        await RunAsync(async sut => changedAgain = await sut.BackfillAsync(Ct));

        changedAgain.Should().Be(0);
        (await TagsAsync(analyzed)).Should().BeEquivalentTo(new Dictionary<Guid, TagSource>
        {
            [_electronicId] = TagSource.FileMetadata,
            [_technoId] = TagSource.FileMetadata,
            [_houseId] = TagSource.Auto,
        });
        (await TagsAsync(outdated)).Keys.Should().BeEquivalentTo([_electronicId, _technoId]);
        (await TagsAsync(ruledOut)).Should().BeEmpty();
    }

    [Fact]
    public async Task Backfill_gives_an_analysis_tag_back_when_the_genre_no_longer_matches()
    {
        var fileId = await SeedFileAsync("Techno", (_technoId, TagSource.Auto));
        await RunAsync(sut => sut.BackfillAsync(Ct));

        await using (var db = fixture.CreateDbContext())
        {
            await db.MediaMetadata
                .Where(m => m.FileId == fileId)
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.Genre, "Music"), Ct);
        }

        await RunAsync(sut => sut.BackfillAsync(Ct));

        (await TagsAsync(fileId)).Should().BeEquivalentTo(new Dictionary<Guid, TagSource>
        {
            [_technoId] = TagSource.Auto,
        });
    }

    [Fact]
    public async Task Sweep_skips_files_whose_analysis_only_confirmed_their_own_genre()
    {
        var confirmed = await SeedFileAsync("Techno", (_technoId, TagSource.Auto), (_electronicId, TagSource.Auto));
        var notSynced = await SeedFileAsync("Techno");
        await SeedFinishedAnalysisAsync(confirmed, notSynced);
        await RunAsync(sut => sut.BackfillAsync(Ct));

        await using var db = fixture.CreateDbContext();
        var candidates = await new EssentiaBatchFileRepository(db).GetAutoTagBackstopCandidatesAsync(Ct);

        (await TagsAsync(confirmed)).Values.Should().OnlyContain(source => source == TagSource.FileMetadata);
        candidates.Should().BeEquivalentTo([notSynced]);
    }

    private async Task SeedFinishedAnalysisAsync(params Guid[] fileIds)
    {
        await using var db = fixture.CreateDbContext();
        var batch = new EssentiaBatchBuilder().Build();
        db.EssentiaBatches.Add(batch);

        foreach (var fileId in fileIds)
        {
            var job = new JobBuilder().WithUser(_userId).WithStatus(JobStatus.Ready).Build();
            db.EssentiaBatchFiles.Add(
                new EssentiaBatchFileBuilder().WithBatch(batch.Id).WithJob(job).WithFile(fileId).Build());
        }

        await db.SaveChangesAsync(Ct);
    }

    private async Task RunAsync(Func<EmbeddedGenreTagService, Task> act, bool autotagging = true)
    {
        await using var db = fixture.CreateDbContext();

        // No analysis model, which is the setup this feature exists for
        var capabilities = new ProcessingCapabilities { Autotagging = autotagging, AudioAnalysis = false };

        await act(new EmbeddedGenreTagService(new TagRepository(db), Options.Create(capabilities)));
    }

    private async Task<Dictionary<Guid, TagSource>> TagsAsync(Guid fileId)
    {
        await using var db = fixture.CreateDbContext();

        return await db.FileTags
            .Where(ft => ft.FileId == fileId)
            .ToDictionaryAsync(ft => ft.TagId, ft => ft.Source, Ct);
    }

    private Task<Guid> SeedFileAsync(string genre, params (Guid TagId, TagSource Source)[] tags)
        => SeedFileAsync(genre, "audio/mpeg", tags);

    private async Task<Guid> SeedFileAsync(string genre, string mimeType,
        params (Guid TagId, TagSource Source)[] tags)
    {
        await using var db = fixture.CreateDbContext();
        var file = new FileBuilder().WithOwner(_userId).WithMimeType(mimeType).Build();

        db.Files.Add(file);
        db.MediaMetadata.Add(new MediaMetadata { Id = Guid.NewGuid(), FileId = file.Id, Genre = genre });
        db.FileTags.AddRange(tags.Select(tag => new FileTag
        {
            FileId = file.Id,
            TagId = tag.TagId,
            Source = tag.Source,
            Confidence = tag.Source == TagSource.Auto ? 0.8 : null,
            CreatedAt = DateTime.UtcNow,
        }));
        await db.SaveChangesAsync(Ct);

        return file.Id;
    }

    private Tag GenreTag(Guid id, string name, string externalKey, Guid? parentId) => new TagBuilder()
        .WithId(id)
        .WithName(name)
        .WithExternalKey(externalKey)
        .WithFacet(TagFacet.Genre)
        .WithParent(parentId)
        .WithOwner(_userId)
        .Build();
}
