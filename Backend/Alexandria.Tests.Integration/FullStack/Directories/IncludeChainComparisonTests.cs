using System.Net.Http.Json;
using System.Text;
using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Directories;

/// <summary>
/// Throwaway: records what the folder details, the note attachments folder and restricting a user
/// produce, so the reads behind them can change without changing the output.
/// </summary>
public class IncludeChainComparisonTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private static readonly Guid OwnerId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid TargetId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly Guid BystanderId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000003");
    private static readonly Guid AlbumId = Guid.Parse("dddddddd-0000-0000-0000-000000000001");
    private static readonly Guid DiscId = Guid.Parse("dddddddd-0000-0000-0000-000000000002");
    private static readonly Guid NotesId = Guid.Parse("dddddddd-0000-0000-0000-000000000003");
    private static readonly DateTime Fixed = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FolderDetails_matchTheRecordedResponse()
    {
        await SeedUserAsync(OwnerId, "Owner Name", "owner@example.com");
        await SeedFolderAsync(AlbumId, "Album", parentId: null, updatedAt: null, starred: true);
        await SeedFolderAsync(DiscId, "Disc 1", AlbumId, updatedAt: Fixed.AddDays(1), starred: false);
        await SeedFileWithVersionAsync(f => f.WithOwner(OwnerId).WithDirectory(AlbumId), v => v.WithSize(100));
        await SeedFileWithVersionAsync(f => f.WithOwner(OwnerId).WithDirectory(DiscId), v => v.WithSize(250));

        using var owner = Factory.CreateAuthenticatedClient(OwnerId);

        var album = await owner.GetStringAsync($"/api/directories?directoryId={AlbumId}", Ct);
        var disc = await owner.GetStringAsync($"/api/directories?directoryId={DiscId}", Ct);

        Record("folder-details", album + "\n" + disc);
        (album + "\n" + disc).Should().Be(RecordedFolderDetails);
    }

    [Fact]
    public async Task AttachmentsFolder_skipsTakenNamesAndMatchesTheRecordedResponse()
    {
        await SeedUserAsync(OwnerId, "Owner Name", "owner@example.com");
        await SeedFolderAsync(NotesId, "Notes", parentId: null, updatedAt: null, starred: false,
            systemKind: DirectorySystemKind.Notes);
        await SeedFolderAsync(Guid.NewGuid(), "Attachments", NotesId, updatedAt: null, starred: false,
            deletedAt: Fixed);
        await SeedFolderAsync(Guid.NewGuid(), "attachments 2", NotesId, updatedAt: null, starred: false);

        using var owner = Factory.CreateAuthenticatedClient(OwnerId);

        var response = await owner.PostAsync("/api/notes/attachments-folder", null, Ct);
        var folder = (await response.Content.ReadFromJsonAsync<Dictionary<string, object?>>(Ct))!;

        var again = await owner.PostAsync("/api/notes/attachments-folder", null, Ct);
        var second = (await again.Content.ReadFromJsonAsync<Dictionary<string, object?>>(Ct))!;

        var text = new StringBuilder();
        text.AppendLine($"status={(int)response.StatusCode} again={(int)again.StatusCode}");
        text.AppendLine($"name={folder["name"]} parent={folder["parentId"]} size={folder["size"]}");
        text.AppendLine($"owner={folder["ownerUserDto"]} starred={folder["isStarred"]} kind={folder["systemKind"]}");
        text.AppendLine($"sameFolderAgain={Equals(folder["id"]?.ToString(), second["id"]?.ToString())}");
        text.AppendLine($"folders={string.Join(",", await FolderNamesUnderAsync(NotesId))}");

        Record("attachments", text.ToString());
        text.ToString().Should().Be(RecordedAttachments);
    }

    [Fact]
    public async Task RestrictUser_revokesOnlyTheTargetsLiveTokensAsRecorded()
    {
        await SeedUserAsync(TargetId, "Target", "target@example.com");
        await SeedUserAsync(BystanderId, "Bystander", "bystander@example.com");

        await SeedTokenAsync("target-live-1", TargetId);
        await SeedTokenAsync("target-live-2", TargetId);
        await SeedTokenAsync("target-revoked", TargetId, revokedAt: Fixed);
        await SeedTokenAsync("target-deleted", TargetId, deletedAt: Fixed);
        await SeedTokenAsync("bystander-live", BystanderId);

        using var admin = Factory.CreateAuthenticatedClient(UserId, "Admin");
        var started = DateTime.UtcNow;

        var response = await admin.PatchAsJsonAsync("/api/users/restrict",
            new { UserId = TargetId, LockoutEndDate = DateTime.UtcNow.AddDays(3) }, Ct);

        var text = new StringBuilder();
        text.AppendLine($"status={(int)response.StatusCode}");

        foreach (var token in await TokensAsync())
        {
            text.AppendLine($"{token.Token} revoked={token.IsRevoked} " +
                            $"revokedAt={Stamp(token.RevokedAt, started)} updatedAt={Stamp(token.UpdatedAt, started)} " +
                            $"sameStamp={token.RevokedAt == token.UpdatedAt} updatedBy={Who(token.UpdatedBy)} " +
                            $"deletedAt={Stamp(token.DeletedAt, started)} expires={token.ExpiresAt:O} " +
                            $"session={token.SessionId} ip={token.CreatedByIp} agent={token.UserAgent}");
        }

        Record("restrict", text.ToString());
        text.ToString().Should().Be(RecordedRestrict);
    }

    [Fact]
    public async Task Rename_toALiveSiblingsName_isRefused_butKeepingItsOwnNameIsNot()
    {
        await SeedUserAsync(OwnerId, "Owner Name", "owner@example.com");
        await SeedFolderAsync(AlbumId, "Album", parentId: null, updatedAt: null, starred: false);
        await SeedFolderAsync(DiscId, "Disc 1", AlbumId, updatedAt: null, starred: false);
        await SeedFolderAsync(Guid.NewGuid(), "Disc 2", AlbumId, updatedAt: null, starred: false);

        using var owner = Factory.CreateAuthenticatedClient(OwnerId);

        var clash = await owner.PatchAsJsonAsync($"/api/directories/{DiscId}", new { Name = "Disc 2" }, Ct);
        var clashBody = await clash.Content.ReadAsStringAsync(Ct);
        var itself = await owner.PatchAsJsonAsync($"/api/directories/{DiscId}", new { Name = "Disc 1" }, Ct);

        clash.StatusCode.Should().Be(System.Net.HttpStatusCode.Conflict, clashBody);
        itself.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
    }

    private const string RecordedFolderDetails = """
        {"directory":{"id":"dddddddd-0000-0000-0000-000000000001","name":"Album","parentId":"00000000-0000-0000-0000-000000000000","createdAt":"2026-11-01T12:00:00Z","updatedAt":"2026-11-01T12:00:00Z","ownerUserDto":{"id":"aaaaaaaa-0000-0000-0000-000000000001","email":"owner@example.com","name":"Owner Name"},"isStarred":true,"size":350,"systemKind":null}}
        {"directory":{"id":"dddddddd-0000-0000-0000-000000000002","name":"Disc 1","parentId":"dddddddd-0000-0000-0000-000000000001","createdAt":"2026-11-01T12:00:00Z","updatedAt":"2026-11-02T12:00:00Z","ownerUserDto":{"id":"aaaaaaaa-0000-0000-0000-000000000001","email":"owner@example.com","name":"Owner Name"},"isStarred":false,"size":250,"systemKind":null}}
        """;

    private const string RecordedAttachments = """
        status=200 again=200
        name=Attachments 3 parent=dddddddd-0000-0000-0000-000000000003 size=0
        owner={"id":"aaaaaaaa-0000-0000-0000-000000000001","email":"owner@example.com","name":"Owner Name"} starred=False kind=
        sameFolderAgain=True
        folders=Attachments(trashed),Attachments 3,attachments 2

        """;

    private const string RecordedRestrict = """
        status=200
        bystander-live revoked=False revokedAt=null updatedAt=null sameStamp=True updatedBy=null deletedAt=null expires=2027-11-01T12:00:00.0000000Z session=eeeeeeee-0000-0000-0000-000000000001 ip=10.0.0.1 agent=test-agent
        target-deleted revoked=False revokedAt=null updatedAt=null sameStamp=True updatedBy=null deletedAt=fixed expires=2027-11-01T12:00:00.0000000Z session=eeeeeeee-0000-0000-0000-000000000001 ip=10.0.0.1 agent=test-agent
        target-live-1 revoked=True revokedAt=now updatedAt=now sameStamp=True updatedBy=null deletedAt=null expires=2027-11-01T12:00:00.0000000Z session=eeeeeeee-0000-0000-0000-000000000001 ip=10.0.0.1 agent=test-agent
        target-live-2 revoked=True revokedAt=now updatedAt=now sameStamp=True updatedBy=null deletedAt=null expires=2027-11-01T12:00:00.0000000Z session=eeeeeeee-0000-0000-0000-000000000001 ip=10.0.0.1 agent=test-agent
        target-revoked revoked=True revokedAt=fixed updatedAt=fixed sameStamp=True updatedBy=null deletedAt=null expires=2027-11-01T12:00:00.0000000Z session=eeeeeeee-0000-0000-0000-000000000001 ip=10.0.0.1 agent=test-agent

        """;

    // Writes each run's output to the scratchpad so the old and new runs can be compared whole
    private static void Record(string name, string output)
    {
        var phase = Environment.GetEnvironmentVariable("COMPARE_PHASE") ?? "run";
        System.IO.File.WriteAllText($"/tmp/claude-1000/s/870661943883/scratchpad/{name}-{phase}.txt", output);
    }

    private static string Stamp(DateTime? value, DateTime started)
    {
        if (value is null) return "null";
        if (value == Fixed) return "fixed";
        if (value >= started.AddSeconds(-5)) return "now";

        return "other";
    }

    private string Who(Guid? id)
    {
        if (id is null) return "null";
        if (id == UserId) return "admin";
        if (id == TargetId) return "target";

        return "other";
    }

    private async Task SeedUserAsync(Guid id, string name, string email)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        db.Users.Add(new UserBuilder().WithId(id).WithName(name).WithEmail(email).WithCreatedAt(Fixed).Build());
        await db.SaveChangesAsync(Ct);
    }

    private async Task SeedFolderAsync(Guid id, string name, Guid? parentId, DateTime? updatedAt, bool starred,
        DirectorySystemKind? systemKind = null, DateTime? deletedAt = null)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        var folder = new DirectoryBuilder()
            .WithId(id)
            .WithName(name)
            .WithOwner(OwnerId)
            .WithParent(parentId)
            .WithCreatedAt(Fixed)
            .WithUpdatedAt(updatedAt)
            .WithStarred(starred)
            .WithDeletedAt(deletedAt)
            .Build();
        folder.SystemKind = systemKind;

        db.Directories.Add(folder);
        await db.SaveChangesAsync(Ct);
    }

    private async Task SeedTokenAsync(string token, Guid userId, DateTime? revokedAt = null,
        DateTime? deletedAt = null)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = token,
            UserId = userId,
            ExpiresAt = Fixed.AddYears(1),
            IsRevoked = revokedAt is not null,
            RevokedAt = revokedAt,
            SessionId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000001"),
            SessionStartedAt = Fixed,
            CreatedByIp = "10.0.0.1",
            UserAgent = "test-agent",
            Client = SessionClient.Browser,
            CreatedAt = Fixed,
            UpdatedAt = revokedAt,
            DeletedAt = deletedAt,
        });
        await db.SaveChangesAsync(Ct);
    }

    private async Task<List<string>> FolderNamesUnderAsync(Guid parentId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        return await db.Directories
            .Where(d => d.ParentId == parentId)
            .OrderBy(d => d.Name)
            .Select(d => d.Name + (d.DeletedAt == null ? "" : "(trashed)"))
            .ToListAsync(Ct);
    }

    private async Task<List<RefreshToken>> TokensAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        return await db.RefreshTokens.AsNoTracking().OrderBy(t => t.Token).ToListAsync(Ct);
    }
}
