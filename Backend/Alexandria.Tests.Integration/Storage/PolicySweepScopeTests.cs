using System.Text.Json;
using Alexandria.Common;
using Alexandria.Common.Policies;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Infrastructure;
using Alexandria.Infrastructure.DocumentWorker;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Directory = Alexandria.Data.Models.Directory;

namespace Alexandria.Tests.Integration.Storage;

/// <summary>
/// A limited sweep walks only the trees or folders it was sent, so it has to land on exactly what
/// the full walk of the policy would keep inside that limit. Checked against every folder of a
/// library that mixes inherited, folder-only, emptied and nested policies.
/// </summary>
[Collection("Database")]
public class PolicySweepScopeTests(DatabaseFixture fixture) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Dictionary<string, Directory> _folders = [];
    private readonly Dictionary<string, Guid> _filesByFolder = [];
    private readonly List<DirectoryPolicy> _policies = [];
    private ServiceProvider _provider = null!;

    public async ValueTask InitializeAsync()
    {
        await using (var db = fixture.CreateDbContext())
        {
            db.Users.Add(new UserBuilder().WithId(_userId).Build());
            await db.SaveChangesAsync(Ct);
        }

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:AlexandriaPostgres"] = fixture.ConnectionString,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddWorkerDatabase(config);
        services.AddServices();

        _provider = services.BuildServiceProvider();

        await SeedLibraryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        await fixture.ResetAsync();
    }

    /// <summary>
    /// Library (inherited)
    ///   Music
    ///     Album A / Disc 1
    ///     Album B (own inherited policy) / Disc B1
    ///   Videos (policy for this folder only) / Clips
    ///   Docs (inherited policy whose only rule is deleted) / Scans
    ///   Trashed (deleted) / Under trashed
    ///   Archive (own inherited policy) / Old (own inherited policy) / Older
    /// Outside / Inner
    /// </summary>
    private async Task SeedLibraryAsync()
    {
        await FolderAsync("Library", null);
        await FolderAsync("Music", "Library");
        await FolderAsync("Album A", "Music");
        await FolderAsync("Disc 1", "Album A");
        await FolderAsync("Album B", "Music");
        await FolderAsync("Disc B1", "Album B");
        await FolderAsync("Videos", "Library");
        await FolderAsync("Clips", "Videos");
        await FolderAsync("Docs", "Library");
        await FolderAsync("Scans", "Docs");
        await FolderAsync("Trashed", "Library", deleted: true);
        await FolderAsync("Under trashed", "Trashed");
        await FolderAsync("Archive", "Library");
        await FolderAsync("Old", "Archive");
        await FolderAsync("Older", "Old");
        await FolderAsync("Outside", null);
        await FolderAsync("Inner", "Outside");

        await PolicyAsync("Library", inherited: true);
        await PolicyAsync("Album B", inherited: true);
        await PolicyAsync("Videos", inherited: false);
        await PolicyAsync("Docs", inherited: true, ruleDeleted: true);
        await PolicyAsync("Archive", inherited: true);
        await PolicyAsync("Old", inherited: true);

        foreach (var name in _folders.Keys)
            _filesByFolder[name] = await FileAsync(name);
    }

    [Fact]
    public async Task SubtreeLimit_everyFolderAsTheRoot_matchesTheFullWalkInsideThatTree()
    {
        await using var scope = _provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        foreach (var policy in await LivePoliciesAsync(unitOfWork))
        {
            var full = await PolicyScope.ResolveGovernedDirectoryIdsAsync(unitOfWork, policy, Ct);

            foreach (var folder in _folders.Values)
            {
                var tree = (await unitOfWork.Directories.GetSubtreeAsync([folder.Id], Ct)).Select(n => n.Id).ToList();
                var expected = PolicyScope.LimitTo(full, tree);

                var swept = await PolicyScope.ResolveSweptDirectoryIdsAsync(unitOfWork, policy, [folder.Id], null, Ct);

                swept.Should().BeEquivalentTo(expected,
                    $"policy on {NameOf(policy.DirectoryId)} limited to {folder.Name}");
            }
        }
    }

    [Fact]
    public async Task SubtreeLimit_siblingAndNestedRoots_matchTheFullWalkInsideThoseTrees()
    {
        await using var scope = _provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        Guid[][] rootSets =
        [
            [Id("Album A"), Id("Album B")],
            [Id("Music"), Id("Disc 1")],
            [Id("Clips"), Id("Scans"), Id("Older")],
            [Id("Inner"), Id("Disc B1")],
            [Id("Under trashed"), Id("Album A")],
        ];

        foreach (var policy in await LivePoliciesAsync(unitOfWork))
        {
            var full = await PolicyScope.ResolveGovernedDirectoryIdsAsync(unitOfWork, policy, Ct);

            foreach (var roots in rootSets)
            {
                var tree = (await unitOfWork.Directories.GetSubtreeAsync(roots, Ct)).Select(n => n.Id).ToList();
                var expected = PolicyScope.LimitTo(full, tree);

                var swept = await PolicyScope.ResolveSweptDirectoryIdsAsync(unitOfWork, policy, roots, null, Ct);

                swept.Should().BeEquivalentTo(expected,
                    $"policy on {NameOf(policy.DirectoryId)} limited to {string.Join(", ", roots.Select(NameOf))}");
            }
        }
    }

    [Fact]
    public async Task FileLimit_everyFolder_keepsItExactlyWhenTheFullWalkGovernsIt()
    {
        await using var scope = _provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        foreach (var policy in await LivePoliciesAsync(unitOfWork))
        {
            var full = await PolicyScope.ResolveGovernedDirectoryIdsAsync(unitOfWork, policy, Ct);

            foreach (var (name, fileId) in _filesByFolder)
            {
                var folder = _folders[name];

                List<Guid> expected = [];
                if (full.Contains(folder.Id)) expected.Add(folder.Id);

                var swept = await PolicyScope.ResolveSweptDirectoryIdsAsync(unitOfWork, policy, null, [fileId], Ct);

                swept.Should().BeEquivalentTo(expected, $"policy on {NameOf(policy.DirectoryId)}, file in {name}");
            }
        }
    }

    [Fact]
    public async Task FileLimit_filesInSeveralFolders_keepsOnlyTheGovernedOnes()
    {
        await using var scope = _provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var library = (await unitOfWork.DirectoryPolicies.GetByIdAsync(PolicyOn("Library").Id, Ct))!;

        Guid[] files = [_filesByFolder["Disc 1"], _filesByFolder["Disc B1"], _filesByFolder["Clips"],
            _filesByFolder["Inner"], _filesByFolder["Scans"]];

        var swept = await PolicyScope.ResolveSweptDirectoryIdsAsync(unitOfWork, library, null, files, Ct);

        swept.Should().BeEquivalentTo([Id("Disc 1"), Id("Clips"), Id("Scans")]);
    }

    [Fact]
    public async Task FallbackAfterDeletingAPolicy_sweepsOnlyThatFoldersTree()
    {
        await using (var db = fixture.CreateDbContext())
        {
            var albumB = PolicyOn("Album B");
            db.PolicyRules.RemoveRange(db.PolicyRules.Where(r => r.PolicyId == albumB.Id));
            db.DirectoryPolicies.Remove(db.DirectoryPolicies.Single(p => p.Id == albumB.Id));
            await db.SaveChangesAsync(Ct);
        }

        await using var scope = _provider.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var library = (await unitOfWork.DirectoryPolicies.GetByIdAsync(PolicyOn("Library").Id, Ct))!;

        var swept = await PolicyScope.ResolveSweptDirectoryIdsAsync(unitOfWork, library, [Id("Album B")], null, Ct);

        swept.Should().BeEquivalentTo([Id("Album B"), Id("Disc B1")]);
    }

    private async Task<List<DirectoryPolicy>> LivePoliciesAsync(IUnitOfWork unitOfWork)
    {
        var loaded = new List<DirectoryPolicy>();

        foreach (var seeded in _policies)
            loaded.Add((await unitOfWork.DirectoryPolicies.GetByIdAsync(seeded.Id, Ct))!);

        // A sweep only ever runs for a policy with a live rule
        return loaded.Where(p => p.Rules.Any(r => r.DeletedAt == null)).ToList();
    }

    private Guid Id(string name) => _folders[name].Id;

    private string NameOf(Guid directoryId) => _folders.Values.Single(f => f.Id == directoryId).Name;

    private DirectoryPolicy PolicyOn(string folder) => _policies.Single(p => p.DirectoryId == Id(folder));

    private async Task FolderAsync(string name, string? parent, bool deleted = false)
    {
        Guid? parentId = null;
        if (parent is not null) parentId = Id(parent);

        DateTime? deletedAt = null;
        if (deleted) deletedAt = DateTime.UtcNow;

        var directory = new DirectoryBuilder()
            .WithOwner(_userId)
            .WithName(name)
            .WithParent(parentId)
            .WithDeletedAt(deletedAt)
            .Build();

        await using var db = fixture.CreateDbContext();
        db.Directories.Add(directory);
        await db.SaveChangesAsync(Ct);

        _folders[name] = directory;
    }

    private async Task PolicyAsync(string folder, bool inherited, bool ruleDeleted = false)
    {
        DateTime? ruleDeletedAt = null;
        if (ruleDeleted) ruleDeletedAt = DateTime.UtcNow;

        var policy = new DirectoryPolicy
        {
            Id = Guid.NewGuid(),
            DirectoryId = Id(folder),
            InheritedByChildren = inherited,
            CreatedAt = DateTime.UtcNow,
        };

        await using var db = fixture.CreateDbContext();
        db.DirectoryPolicies.Add(policy);
        db.PolicyRules.Add(new PolicyRule
        {
            Id = Guid.NewGuid(),
            PolicyId = policy.Id,
            ActionType = PolicyActionType.Transcode,
            TriggerType = PolicyTriggerType.FileGroup,
            TriggerValue = "Audio",
            Priority = 10,
            Parameters = JsonDocument.Parse("""{"audioRungs":[2],"videoRungs":[],"generateThumbnail":true}"""),
            CreatedAt = DateTime.UtcNow,
            DeletedAt = ruleDeletedAt,
        });
        await db.SaveChangesAsync(Ct);

        _policies.Add(policy);
    }

    private async Task<Guid> FileAsync(string folder)
    {
        var file = new FileBuilder()
            .WithOwner(_userId)
            .WithDirectory(Id(folder))
            .WithMimeType("audio/mpeg")
            .Build();

        await using var db = fixture.CreateDbContext();
        db.Files.Add(file);
        await db.SaveChangesAsync(Ct);

        return file.Id;
    }
}
