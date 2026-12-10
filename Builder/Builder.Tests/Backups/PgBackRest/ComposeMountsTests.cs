using AwesomeAssertions;
using Builder.Backups;
using Builder.Backups.PgBackRest.Services;

namespace Builder.Tests.Backups.PgBackRest;

public sealed class ComposeMountsTests
{
    [Fact]
    public void Read_namedVolumes_areResolvedToTheirDockerNames()
    {
        var mounts = ComposeMounts.Read(Config("""{"type":"volume","source":"repo","target":"/var/lib/pgbackrest"}"""));

        mounts.Should().BeEquivalentTo(new ComposeMounts
        {
            DataVolume = "p_data",
            ClientVolume = "p_client",
            ServerVolume = "p_server",
            RepositorySource = "p_repo",
            RepositoryIsFolder = false,
        });
    }

    [Fact]
    public void Read_folderForTheRepository_isKeptAsAPath()
    {
        var mounts = ComposeMounts.Read(Config("""{"type":"bind","source":"/backups/alexandria-pgbackrest","target":"/var/lib/pgbackrest"}"""))!;

        mounts.RepositorySource.Should().Be("/backups/alexandria-pgbackrest");
        mounts.RepositoryIsFolder.Should().BeTrue();
    }

    [Fact]
    public void Read_composeFileWithoutBackupContainer_isNull() =>
        ComposeMounts.Read("""{"services":{"postgres":{}},"volumes":{}}""").Should().BeNull();

    // Updating only the database's line for a new Postgres version would leave backups on the old data
    [Fact]
    public void Read_backupContainerOnAnotherDataVolume_asksForNewerSource()
    {
        var config = Config("""{"type":"volume","source":"repo","target":"/var/lib/pgbackrest"}""")
            .Replace("""{"type":"volume","source":"data","target":"/var/lib/postgresql","read_only":true}""",
                """{"type":"volume","source":"old","target":"/var/lib/postgresql","read_only":true}""", StringComparison.Ordinal)
            .Replace("\"repo\":{\"name\":\"p_repo\"}", "\"repo\":{\"name\":\"p_repo\"},\"old\":{\"name\":\"p_old\"}", StringComparison.Ordinal);

        var read = () => ComposeMounts.Read(config);

        read.Should().Throw<BackupException>().WithMessage("*different database volume*");
    }

    private static string Config(string repository) =>
        """
        {"services":{
          "postgres":{"environment":{"POSTGRES_PASSWORD":"secret"},"volumes":[
            {"type":"volume","source":"data","target":"/var/lib/postgresql"},
            {"type":"volume","source":"client","target":"/etc/pgbackrest","read_only":true}]},
          "pgbackrest":{"volumes":[
            {"type":"volume","source":"server","target":"/etc/pgbackrest","read_only":true},
            REPOSITORY,
            {"type":"volume","source":"data","target":"/var/lib/postgresql","read_only":true}]}},
         "volumes":{"data":{"name":"p_data"},"client":{"name":"p_client"},"server":{"name":"p_server"},"repo":{"name":"p_repo"}}}
        """.Replace("REPOSITORY", repository, StringComparison.Ordinal);
}
