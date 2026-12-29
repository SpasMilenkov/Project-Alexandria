using Alexandria.Data.Context;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using Directory = Alexandria.Data.Models.Directory;

namespace Alexandria.Tests.Integration.Storage;

/// <summary>
/// Home could hold live folders with the same name before the name index covered it, so upgrading
/// has to number them instead of failing.
/// </summary>
[Collection("Database")]
public class DirectoryNameMigrationTests(DatabaseFixture fixture)
{
    private const string MigrationBefore = "20261208103445_AddFileFavorites";

    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _otherUserId = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Directory Folder(string name, int createdDay, Guid? parentId = null, bool trashed = false,
        DirectorySystemKind? systemKind = null, Guid? ownerId = null)
    {
        var folder = new DirectoryBuilder()
            .WithName(name)
            .WithOwner(ownerId ?? _userId)
            .WithParent(parentId)
            .WithDeletedAt(trashed ? Start.AddDays(100) : null)
            .Build();

        folder.CreatedAt = Start.AddDays(createdDay);
        folder.SystemKind = systemKind;

        return folder;
    }

    [Fact]
    public async Task Upgrade_duplicatesInHome_areNumberedAndEverythingElseKeepsItsName()
    {
        var longName = new string('a', 255);

        var oldest = Folder("Music", createdDay: 1);
        var second = Folder("Music", createdDay: 2);
        var third = Folder("Music", createdDay: 3);
        var alreadyNumbered = Folder("Music (2)", createdDay: 4);
        var trashed = Folder("Music", createdDay: 0, trashed: true);
        var otherUsers = Folder("Music", createdDay: 5, ownerId: _otherUserId);
        var inAFolder = Folder("Music", createdDay: 6, parentId: oldest.Id);

        var plainNotes = Folder("Notes", createdDay: 1);
        var systemNotes = Folder("Notes", createdDay: 2, systemKind: DirectorySystemKind.Notes);

        var firstLong = Folder(longName, createdDay: 1);
        var secondLong = Folder(longName, createdDay: 2);

        await using var database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Ct);

        await using (var db = database.CreateDbContext())
        {
            await db.Database.MigrateAsync(MigrationBefore, Ct);

            db.Users.Add(new UserBuilder().WithId(_userId).Build());
            db.Users.Add(new UserBuilder().WithId(_otherUserId).Build());
            await db.SaveChangesAsync(Ct);

            db.Directories.AddRange(oldest, second, third, alreadyNumbered, trashed, otherUsers, inAFolder,
                plainNotes, systemNotes, firstLong, secondLong);
            await db.SaveChangesAsync(Ct);

            await db.Database.MigrateAsync(Ct);
        }

        await using var read = database.CreateDbContext();
        var names = await read.Directories.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name, Ct);

        names[oldest.Id].Should().Be("Music");
        names[second.Id].Should().Be("Music (3)");
        names[third.Id].Should().Be("Music (4)");
        names[alreadyNumbered.Id].Should().Be("Music (2)");
        names[trashed.Id].Should().Be("Music");
        names[otherUsers.Id].Should().Be("Music");
        names[inAFolder.Id].Should().Be("Music");

        names[systemNotes.Id].Should().Be("Notes");
        names[plainNotes.Id].Should().Be("Notes (2)");

        names[firstLong.Id].Should().Be(longName);
        names[secondLong.Id].Should().Be(new string('a', 251) + " (2)");

        var renamed = await read.AuditLogs
            .Where(a => a.EventCode == AuditEventCode.DirectoryRenamed)
            .Select(a => a.EntityId)
            .ToListAsync(Ct);
        renamed.Should().BeEquivalentTo([second.Id, third.Id, plainNotes.Id, secondLong.Id]);
    }

    /// <summary>A database of its own, since the shared one is already on the newest schema.</summary>
    private sealed class ScratchDatabase : IAsyncDisposable
    {
        private readonly string _serverConnection;
        private readonly string _name = $"scratch_{Guid.NewGuid():N}";

        private ScratchDatabase(string serverConnection) => _serverConnection = serverConnection;

        public static async Task<ScratchDatabase> CreateAsync(string serverConnection, CancellationToken ct)
        {
            var database = new ScratchDatabase(serverConnection);
            await database.RunOnServerAsync($"CREATE DATABASE \"{database._name}\"", ct);

            return database;
        }

        public AlexandriaDbContext CreateDbContext()
        {
            var connection = new NpgsqlConnectionStringBuilder(_serverConnection) { Database = _name, Pooling = false };

            return new AlexandriaDbContext(new DbContextOptionsBuilder<AlexandriaDbContext>()
                .UseNpgsql(connection.ToString())
                .Options);
        }

        public async ValueTask DisposeAsync() =>
            await RunOnServerAsync($"DROP DATABASE IF EXISTS \"{_name}\" WITH (FORCE)", CancellationToken.None);

        private async Task RunOnServerAsync(string sql, CancellationToken ct)
        {
            await using var server = new NpgsqlConnection(_serverConnection);
            await server.OpenAsync(ct);
            await using var command = new NpgsqlCommand(sql, server);
            await command.ExecuteNonQueryAsync(ct);
        }
    }
}
