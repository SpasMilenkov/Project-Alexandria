using AwesomeAssertions;
using Builder.Backups;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;

namespace Builder.Tests.Backups.PgBackRest;

public sealed class PgBackRestInfoTests
{
    // Shortened from pgBackRest 2.60's output for two repositories.
    private const string Info =
        """
        [{"name":"alexandria","status":{"code":0,"message":"ok"},
          "db":[{"id":1,"repo-key":1,"system-id":7,"version":"17"},{"id":2,"repo-key":1,"system-id":8,"version":"18"},
                {"id":1,"repo-key":2,"system-id":7,"version":"17"},{"id":2,"repo-key":2,"system-id":8,"version":"18"}],
          "backup":[
            {"label":"20261201-090000F","type":"full","error":false,
             "database":{"id":1,"repo-key":1},"timestamp":{"start":1764579600,"stop":1764579604},
             "info":{"size":50000000,"delta":50000000,"repository":{"size":8900000,"delta":8900000}}},
            {"label":"20261209-101500F","type":"full","error":false,"annotation":{"alexandria-migration":"20261201000000_Latest"},
             "database":{"id":2,"repo-key":2},"timestamp":{"start":1765275300,"stop":1765275303},
             "info":{"size":52000000,"delta":52000000,"repository":{"size":9000000,"delta":9000000}}},
            {"label":"20261209-101000F","type":"full","error":false,
             "database":{"id":2,"repo-key":1},"timestamp":{"start":1765275000,"stop":1765275004},
             "info":{"size":52000000,"delta":52000000,"repository":{"size":9100000,"delta":9100000}}},
            {"label":"20261209-101000F_20261209-120000I","type":"incr","error":true,
             "database":{"id":2,"repo-key":1},"timestamp":{"start":1765281600,"stop":1765281601},
             "info":{"size":52000000,"delta":10000,"repository":{"size":9100000,"delta":2000}}}
          ]},
         {"name":"other","status":{"code":99,"message":"other"},"db":[],"backup":[]}]
        """;

    [Fact]
    public void Backups_readsEachRepositorysOwnAndSkipsFailedOnesAndOlderVersions()
    {
        var backups = PgBackRestInfo.Backups(Info, "alexandria");

        backups.Select(backup => (backup.Label, backup.Repository)).Should().Equal(("20261209-101000F", BackupRepository.Folder),
            ("20261209-101500F", BackupRepository.Bucket));
        backups[1].Should().BeEquivalentTo(new
        {
            Kind = BackupKind.Full,
            StoredBytes = 9000000L,
            DatabaseBytes = 52000000L,
            Migration = "20261201000000_Latest",
            FinishedAt = DateTimeOffset.FromUnixTimeSeconds(1765275303),
        });
        backups[0].Migration.Should().BeNull();
    }

    [Fact]
    public void Backups_unknownStanza_isEmpty() => PgBackRestInfo.Backups(Info, "missing").Should().BeEmpty();

    [Fact]
    public void PostgresMajor_isTheNewestDatabases() => PgBackRestInfo.PostgresMajor(Info, "alexandria").Should().Be(18);

    // From pgBackRest 2.60 on a new machine: the bucket holds the stanza, the new folder does not yet.
    private const string NewMachine =
        """
        [{"name":"alexandria","repo":[{"key":1,"status":{"code":1,"message":"missing stanza path"}},{"key":2,"status":{"code":0,"message":"ok"}}],
          "status":{"code":4,"message":"different across repos"}},
         {"name":"other","repo":[{"key":1,"status":{"code":1,"message":"missing stanza path"}},{"key":2,"status":{"code":99,"message":"other"}}],
          "status":{"code":4,"message":"different across repos"}}]
        """;

    [Fact]
    public void Stanzas_readableInTheBucket_countEvenWhenTheFolderLacksThem() =>
        PgBackRestInfo.Stanzas(NewMachine, BackupRepository.Bucket).Should().Equal("alexandria");

    [Fact]
    public void Stanzas_otherRepository_hasNone() => PgBackRestInfo.Stanzas(NewMachine, BackupRepository.Folder).Should().BeEmpty();

    [Fact]
    public void Backups_inARepositoryTheBuilderDidNotSetUp_failInsteadOfGuessing()
    {
        var info = Info.Replace("\"id\":2,\"repo-key\":2}", "\"id\":2,\"repo-key\":3}", StringComparison.Ordinal)
            .Replace("{\"id\":2,\"repo-key\":2,", "{\"id\":2,\"repo-key\":3,", StringComparison.Ordinal);

        var read = () => PgBackRestInfo.Backups(info, "alexandria");

        read.Should().Throw<BackupException>().WithMessage("*repository 3*");
    }

    // pgBackRest 2.60.1's own answer for a stanza no repository holds.
    private const string Missing =
        """
        [{"archive":[],"backup":[],"cipher":"aes-256-cbc","db":[],"name":"alexandria",
          "repo":[{"cipher":"aes-256-cbc","key":1,"status":{"code":1,"message":"missing stanza path"}}],
          "status":{"code":1,"lock":{"backup":{"held":false},"restore":{"held":false}},"message":"missing stanza path"}}]
        """;

    [Fact]
    public void IsNew_missingFromEveryRepository_isNew() => PgBackRestInfo.IsNew(Missing, "alexandria").Should().BeTrue();

    [Fact]
    public void IsNew_heldByOneRepository_isNotNew() => PgBackRestInfo.IsNew(NewMachine, "alexandria").Should().BeFalse();

    [Fact]
    public void IsNew_aRepositoryThatCannotBeRead_isNotNew() => PgBackRestInfo.IsNew(NewMachine, "other").Should().BeFalse();

    [Fact]
    public void IsNew_stanzaNotInTheReport_isNotNew() => PgBackRestInfo.IsNew(Missing, "another").Should().BeFalse();
}
