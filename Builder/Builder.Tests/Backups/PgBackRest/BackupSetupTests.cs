using AwesomeAssertions;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;

namespace Builder.Tests.Backups.PgBackRest;

public sealed class BackupSetupTests : IDisposable
{
    private const string Passphrase = "abcde-fghij-kmnpq-rstuv-wxyz2-34567";

    private static readonly S3Repository Bucket = new()
    {
        Endpoint = "s3.example.com",
        Bucket = "backups",
        Region = "eu-central-1",
        AccessKey = "access-key-id",
        SecretKey = "secret-access-key",
    };

    private readonly string _root = Directory.CreateTempSubdirectory("builder-pgbackrest-setup-").FullName;
    private readonly FakePgBackRestDocker _docker = new();
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    public BackupSetupTests() => _docker.EnvironmentFile = Path.Combine(_root, ".env");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_secretsStayInTheServerVolume()
    {
        Setup().Run(_docker.Stack, Request() with { EncryptLocal = true, S3 = Bucket, Passphrase = Passphrase }, null, _token);

        var server = string.Join("\n", _docker.Volumes["server"].Values);
        var client = string.Join("\n", _docker.Volumes["client"].Values);

        server.Should().Contain(Passphrase).And.Contain(Bucket.SecretKey).And.Contain("PRIVATE KEY");
        client.Should().NotContain(Passphrase).And.NotContain(Bucket.SecretKey).And.NotContain(Bucket.AccessKey);
        _docker.Volumes["client"].Keys.Should().BeEquivalentTo("pgbackrest.conf", "ca.crt", "client.crt", "client.key");
        _docker.Volumes["server"][PgBackRestConfig.SettingsFile].Should().NotContain(Passphrase).And.NotContain(Bucket.SecretKey);
    }

    [Fact]
    public void Run_databaseWithLargeChangeFiles_switchesThemInPlaceOfTheRestart()
    {
        _docker.ChangeFileMegabytes = 16;

        Setup().Run(_docker.Stack, Request(), null, _token);

        _docker.Steps.Should().ContainInOrder("archiving on in db-1", "shrink change files", "create stanza").And.NotContain("restart database");
    }

    [Fact]
    public void Run_failedCheck_turnsEverythingOffAndRemovesOnlyItsOwnStanza()
    {
        _docker.FailOn = "check";

        var run = () => Setup().Run(_docker.Stack, Request(), null, _token);

        run.Should().Throw<BackupException>().WithMessage("check failed.");
        _docker.Steps.SkipWhile(step => step != "check").Should().Equal("check", "archiving off", "restart database", "delete stanza",
            "remove client", "remove server", "restart backup container");
        _docker.Volumes.Should().BeEmpty();
    }

    [Fact]
    public void Run_stanzaThatExisted_isNeverDeleted()
    {
        _docker.StanzaExisted = true;
        _docker.FailOn = "full backup into 1";

        var run = () => Setup().Run(_docker.Stack, Request(), null, _token);

        run.Should().Throw<BackupException>();
        _docker.Steps.Should().NotContain("delete stanza").And.Contain("archiving off");
    }

    [Fact]
    public void Run_cancelledBeforeArchiving_leavesArchivingAlone()
    {
        using var cancellation = new CancellationTokenSource();
        var token = cancellation.Token;

        var run = () => Setup().Run(_docker.Stack, Request(), stage =>
        {
            if (stage == BackupSetupStage.Restarting) cancellation.Cancel();
        }, token);

        run.Should().Throw<OperationCanceledException>();
        _docker.Steps.Should().NotContain("archiving off").And.EndWith(["remove client", "remove server", "restart backup container"]);
    }

    [Fact]
    public void Run_unexpectedError_isExplainedAfterGoingBack()
    {
        _docker.FailOn = "check";
        _docker.Failure = new InvalidOperationException("boom");

        var run = () => Setup().Run(_docker.Stack, Request(), null, _token);

        run.Should().Throw<BackupException>().WithMessage("*turned off again*boom");
    }

    [Fact]
    public void Run_encryptedWithoutPassphrase_changesNothing()
    {
        var run = () => Setup().Run(_docker.Stack, Request() with { EncryptLocal = true }, null, _token);

        run.Should().Throw<BackupException>();
        _docker.Steps.Should().BeEmpty();
    }

    [Fact]
    public void Run_failed_forgetsTheFolderItChose()
    {
        File.WriteAllText(_docker.EnvironmentFile, "OTHER='kept'\n");
        _docker.FailOn = "check";

        var run = () => Setup().Run(_docker.Stack, Request(), null, _token);

        run.Should().Throw<BackupException>();
        File.ReadAllText(_docker.EnvironmentFile).Should().Be("OTHER='kept'\n");
    }

    [Fact]
    public void Run_failedWithAnotherStacksFolder_keepsThatFolder()
    {
        var first = Path.Combine(_root, "first", BackupSetup.FolderName);
        File.WriteAllText(_docker.EnvironmentFile, $"PGBACKREST_REPOSITORY='{first}'\n");
        _docker.FailOn = "check";

        var run = () => Setup().Run(_docker.Stack, Request(), null, _token);

        run.Should().Throw<BackupException>();
        File.ReadAllText(_docker.EnvironmentFile).Should().Be($"PGBACKREST_REPOSITORY='{first}'\n");
    }

    [Fact]
    public void Run_sharedEnvironmentFile_reusesTheFirstStacksFolder()
    {
        var first = Path.Combine(_root, "first", BackupSetup.FolderName);
        File.WriteAllText(_docker.EnvironmentFile, $"PGBACKREST_REPOSITORY='{first}'\n");

        var result = Setup().Run(_docker.Stack, Request() with { Folder = Path.Combine(_root, "elsewhere") }, null, _token);

        result.Folder.Should().Be(first);
        File.ReadAllText(_docker.EnvironmentFile).Should().Be($"PGBACKREST_REPOSITORY='{first}'\n");
    }

    [Fact]
    public void Inspect_alreadySetUp_refuses()
    {
        _docker.Settings = new BackupSettings { Stanza = "alexandria-local", LocalEncrypted = false, S3 = false, SetUpAt = DateTimeOffset.UnixEpoch };

        var inspect = () => Setup().Inspect(FakeBackupDocker.Local, _token);

        inspect.Should().Throw<BackupException>().WithMessage("*already set up*");
    }

    private BackupSetup Setup() => new(_docker, new BackupFolders { Default = _root }, TimeProvider.System);

    private BackupSetupRequest Request() => new() { Folder = _root, EncryptLocal = false };
}
