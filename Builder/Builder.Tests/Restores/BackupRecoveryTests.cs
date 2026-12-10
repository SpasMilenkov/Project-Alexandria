using AwesomeAssertions;
using Builder.Backups.Files;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Restores;
using Builder.Restores.Models;
using Builder.Restores.Services;
using Builder.Tests.Backups;
using Builder.Tests.Backups.PgBackRest;
using Builder.Tests.Upgrades;

namespace Builder.Tests.Restores;

public sealed class BackupRecoveryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("builder-recovery-").FullName;
    private readonly List<string> _steps = [];
    private readonly FakePgBackRestDocker _backups = new();
    private readonly FakeRestoreDocker _docker;
    private readonly BackupRecovery _recovery;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    public BackupRecoveryTests()
    {
        _backups.EnvironmentFile = Path.Combine(_root, ".env");
        _docker = new FakeRestoreDocker(_steps);
        var setup = new BackupSetup(_backups, new BackupFolders { Default = _root }, TimeProvider.System);
        var stack = new FakeUpgradeDocker(new FakeBackupDocker()) { OnStep = _steps.Add };
        _recovery = new BackupRecovery(_backups, setup, new DatabaseRestore(_backups, _docker, stack, TimeProvider.System), TimeProvider.System);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Recover_failedRestore_removesTheConfiguration()
    {
        _backups.Saved.Add(("20261209-000000F", "full", 2, 1_765_000_000));
        _backups.Settings = new BackupSettings { Stanza = "alexandria", LocalEncrypted = false, S3 = true, SetUpAt = DateTimeOffset.UnixEpoch };
        _docker.FailOn = "pgbackrest restore";

        var connection = new RecoveryConnection { Stanzas = ["alexandria"], AddedRepository = false };
        var recover = () => _recovery.Recover(FakeBackupDocker.Local, _backups.Stack, Request(), connection, "alexandria", null, _token);

        recover.Should().Throw<Exception>();
        _steps.Should().Contain("copy back");
        _backups.Volumes.Should().BeEmpty();
    }

    // Until the user picks a stanza and agrees, a closed terminal must not leave a stack that counts as set up
    [Fact]
    public void Connect_doesNotMarkTheStackSetUp()
    {
        var connection = _recovery.Connect(_backups.Stack, Request(), _token);

        connection.Stanzas.Should().Equal("alexandria-local");
        _backups.Volumes["server"].Keys.Should().NotContain(PgBackRestConfig.SettingsFile);
    }

    [Fact]
    public void Abandon_folderChosenByThisRecovery_isForgottenAgain()
    {
        var connection = _recovery.Connect(_backups.Stack, Request(), _token);

        _recovery.Abandon(_backups.Stack, connection);

        connection.AddedRepository.Should().BeTrue();
        File.ReadAllText(_backups.EnvironmentFile).Should().NotContain(BackupSetup.RepositoryVariable);
        _backups.Volumes.Should().BeEmpty();
    }

    [Fact]
    public void Connect_nothingReadable_forgetsTheFolderAgain()
    {
        _backups.Stanzas = [];

        var connect = () => _recovery.Connect(_backups.Stack, Request(), _token);

        connect.Should().Throw<RestoreException>();
        File.ReadAllText(_backups.EnvironmentFile).Should().NotContain(BackupSetup.RepositoryVariable);
    }

    private BackupSetupRequest Request() => new()
    {
        Folder = _root,
        EncryptLocal = false,
        Passphrase = "abcde-fghij-kmnpq-rstuv-wxyz2-34567",
        S3 = new S3Repository { Endpoint = "s3.example.com", Bucket = "b", Region = "r", AccessKey = "a", SecretKey = "s" },
    };
}
