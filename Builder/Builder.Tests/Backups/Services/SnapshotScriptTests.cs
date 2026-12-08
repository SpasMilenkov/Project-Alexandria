using AwesomeAssertions;
using Builder.Backups;
using Builder.Backups.Services;

namespace Builder.Tests.Backups.Services;

public class SnapshotScriptTests
{
    [Fact]
    public void Parse_reportBetweenWarnings_readsVersionMigrationAndRows()
    {
        var snapshot = SnapshotScript.Parse(
            """
            pg_dump: warning: something harmless
            @alexandria {"dumpExit":0}
            @alexandria {"version" : "16.11"}
            @alexandria {"migration" : "20261201_Latest"}
            @alexandria {"table" : "public.Odd \"Name", "rows" : 1001}
            @alexandria {"table" : "public.Empty", "rows" : 0}
            """);

        snapshot.PostgresVersion.Should().Be("16.11");
        snapshot.LatestMigration.Should().Be("20261201_Latest");
        snapshot.Tables.Should().BeEquivalentTo(new Dictionary<string, long> { ["public.Odd \"Name"] = 1001, ["public.Empty"] = 0 });
    }

    // psql itself succeeds when the pg_dump it started fails
    [Fact]
    public void Parse_dumpFailed_reportsThePostgresError()
    {
        var parse = () => SnapshotScript.Parse(
            """
            pg_dump: error: permission denied
            @alexandria {"dumpExit":1}
            @alexandria {"version" : "16.11"}
            @alexandria {"table" : "public.Files", "rows" : 3}
            """);

        parse.Should().Throw<BackupException>().WithMessage("*permission denied*");
    }

    [Fact]
    public void Parse_noTables_isNotAnEmptySuccess()
    {
        var parse = () => SnapshotScript.Parse("@alexandria {\"dumpExit\":0}\n@alexandria {\"version\":\"16.11\"}");

        parse.Should().Throw<BackupException>();
    }
}
