using AwesomeAssertions;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.Services;
using Builder.Tests.Backups;
using Builder.Tests.Backups.PgBackRest;
using Builder.Upgrades;
using Builder.Upgrades.Models;
using Builder.Upgrades.Services;

namespace Builder.Tests.Upgrades.Services;

public sealed class DatabaseUpgradeTests : IDisposable
{
    private static readonly string[] WentBack = ["remove new-volume", "start old database", "start api nginx"];
    private static readonly BackupSettings Settings = new() { Stanza = "alexandria-local", LocalEncrypted = false, S3 = true, SetUpAt = DateTimeOffset.UnixEpoch };

    private readonly string _root = Directory.CreateTempSubdirectory("builder-upgrade-").FullName;
    private readonly FakeBackupDocker _backup = new();
    private readonly FakePgBackRestDocker _backups = new();
    private readonly FakeUpgradeDocker _docker;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    public DatabaseUpgradeTests() => _docker = new FakeUpgradeDocker(_backup);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_matchingRows_switchesAfterTheBackupAndKeepsTheOldVolume()
    {
        var result = Run(_token);

        _docker.Steps.Should().Equal("read passwords", "stop api nginx", "stop 1", "restore", "switch", "start api nginx");
        result.Should().BeEquivalentTo(new { FromVersion = 16, ToVersion = 18, Rows = 3L, Tables = 2, OldVolume = "old-volume" });
        Path.GetFileName(result.BackupFolder).Should().EndWith("-before-postgres-18");
        Directory.Exists(result.BackupFolder).Should().BeTrue();
    }

    [Fact]
    public void Run_oldDatabaseHasPasswords_givesThemToTheNewOne()
    {
        Run(_token);

        _docker.RestoredPasswordHashes.Should().Be("""{"owner": "SCRAM-SHA-256$old"}""");
    }

    [Fact]
    public void Run_noRoleHasAPassword_keepsTheNewDatabasesOwn()
    {
        _docker.PasswordHashes = null;

        Run(_token);

        _docker.RestoredPasswordHashes.Should().BeNull();
    }

    [Fact]
    public void Run_passwordsCannotBeRead_stopsBeforeTouchingAnything()
    {
        _docker.FailOn = "read passwords";

        var run = () => Run(_token);

        run.Should().Throw<BackupException>();
        _docker.Steps.Should().Equal("read passwords");
    }

    [Fact]
    public void Run_rowsMissingInTheNewVersion_goesBack()
    {
        _docker.Restored = FakeBackupDocker.With(("public.Files", 2), ("public.Tags", 0));

        var run = () => Run(_token);

        run.Should().Throw<UpgradeException>().WithMessage("*public.Files: 3 rows in the database, 2 rows in the copy*");
        _docker.Steps.Should().NotContain("switch");
        _docker.Steps.TakeLast(3).Should().Equal(WentBack);
    }

    // The dev backend runs outside Docker, so stopping containers does not stop it
    [Fact]
    public void Run_databaseStillInUse_goesBackWithoutABackup()
    {
        _docker.Connections = ["Alexandria.Api at 172.18.0.1"];

        var run = () => Run(_token);

        run.Should().Throw<UpgradeException>().WithMessage("*Alexandria.Api at 172.18.0.1*");
        _backup.Dumps.Should().Be(0);
        _docker.Steps.TakeLast(3).Should().Equal(WentBack);
    }

    [Fact]
    public void Run_connectionDuringTheBackup_goesBack()
    {
        _backup.OnTestRestore = () => _docker.Connections = ["psql at 172.18.0.1"];

        var run = () => Run(_token);

        run.Should().Throw<UpgradeException>();
        _docker.Steps.Should().NotContain("restore");
    }

    [Theory]
    [InlineData("stop api nginx", "stop api nginx")]
    [InlineData("stop 1", "stop api nginx 1")]
    [InlineData("restore", "stop api nginx 1")]
    public void Run_cancelledBeforeTheSwitch_finishesStoppingAndGoesBack(string during, string stopAgain)
    {
        using var cancellation = new CancellationTokenSource();
        _docker.OnStep = step =>
        {
            if (step == during) cancellation.Cancel();
        };

        var run = () => Run(cancellation.Token);

        run.Should().Throw<OperationCanceledException>();
        _docker.Steps.TakeLast(4).Should().Equal([stopAgain, .. WentBack]);
    }

    [Fact]
    public void Run_unexpectedError_stillGoesBack()
    {
        _docker.FailOn = "restore";
        _docker.Failure = new TimeoutException("The child process did not terminate.");

        var run = () => Run(_token);

        run.Should().Throw<UpgradeException>().WithMessage("*previous database was started again*did not terminate*");
        _docker.Steps.TakeLast(3).Should().Equal(WentBack);
    }

    // Writing to the terminal of a dropped connection fails
    [Fact]
    public void Run_terminalGone_doesNotStopHalfway()
    {
        Run(_token, _ => throw new IOException("Input/output error")).ToVersion.Should().Be(18);

        _docker.Steps[^1].Should().Be("start api nginx");
    }

    [Fact]
    public void Run_cancelledDuringTheSwitch_finishesInsteadOfLeavingNoDatabase()
    {
        using var cancellation = new CancellationTokenSource();
        _docker.OnStep = step =>
        {
            if (step == "switch") cancellation.Cancel();
        };

        Run(cancellation.Token).ToVersion.Should().Be(18);

        _docker.Steps[^1].Should().Be("start api nginx");
    }

    [Fact]
    public void Run_goingBackPartlyFails_triesTheRestAndSaysWhereTheDataIs()
    {
        _docker.Restored = FakeBackupDocker.With(("public.Files", 2));
        _docker.FailOn = "remove new-volume";

        var run = () => Run(_token);

        run.Should().Throw<UpgradeException>().WithMessage("*unchanged in the volume old-volume*remove new-volume failed*");
        _docker.Steps.TakeLast(3).Should().Equal(WentBack);
    }

    [Fact]
    public void Run_switchFails_neverRemovesTheNewData()
    {
        _docker.FailOn = "switch";

        var run = () => Run(_token);

        run.Should().Throw<UpgradeException>().WithMessage("All data was moved*old-volume*");
        _docker.Steps.Should().NotContain("remove new-volume");
    }

    [Fact]
    public void Run_imageIsNotNewer_stopsBeforeTouchingAnything()
    {
        _docker.ImageVersion = 16;

        var run = () => Run(_token);

        run.Should().Throw<UpgradeException>();
        _docker.Steps.Should().BeEmpty();
    }

    [Fact]
    public void Run_regularBackups_continueOnTheNewVersionBeforeTheAppsStart()
    {
        _backups.Settings = Settings;
        List<string>? beforeApps = null;
        _docker.OnStep = step =>
        {
            if (step == "start api nginx") beforeApps = [.. _backups.Steps];
        };

        var result = Run(_token);

        beforeApps.Should().Equal("check", "point server at db-2", "point client at db-2", "recreate backup container", "upgrade stanza",
            "archiving on in db-2", "restart database", "check");
        _backups.Steps.Should().EndWith(["full backup into 1", "full backup into 2", "info"]);
        result.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void PendingBackups_stanzaStillOnTheOldVersion_isPending()
    {
        _backups.Settings = Settings;
        _backups.BackupsPostgresMajor = 17;

        Upgrade().PendingBackups(FakeBackupDocker.Local, _token).Should().Be(Settings);
    }

    // The move can fail after the stanza moved, before archiving was turned on
    [Fact]
    public void PendingBackups_archivingOff_isPending()
    {
        _backups.Settings = Settings;
        _backups.Archiving = false;

        Upgrade().PendingBackups(FakeBackupDocker.Local, _token).Should().Be(Settings);
    }

    [Fact]
    public void PendingBackups_upToDate_isNothing()
    {
        _backups.Settings = Settings;

        Upgrade().PendingBackups(FakeBackupDocker.Local, _token).Should().BeNull();
    }

    [Fact]
    public void PendingBackups_noRegularBackups_isNothing() => Upgrade().PendingBackups(FakeBackupDocker.Local, _token).Should().BeNull();

    [Fact]
    public void MoveBackups_triesEveryStepAgainThenTakesAFullBackup()
    {
        _backups.Settings = Settings;

        var result = Upgrade().MoveBackups(FakeBackupDocker.Local, Settings, null, _token);

        _backups.Steps.Should().StartWith(["point server at 1", "point client at 1", "recreate backup container", "upgrade stanza",
            "archiving on in 1", "restart database", "check"]);
        result.Backups.Select(backup => backup.Repository).Should().Equal(BackupRepository.Folder, BackupRepository.Bucket);
    }

    [Fact]
    public void MoveBackups_stepFails_throwsWithoutABackup()
    {
        _backups.Settings = Settings;
        _backups.FailOn = "upgrade stanza";

        var move = () => Upgrade().MoveBackups(FakeBackupDocker.Local, Settings, null, _token);

        move.Should().Throw<BackupException>().WithMessage("upgrade stanza failed.");
        _backups.Steps.Should().NotContain(step => step.StartsWith("full backup", StringComparison.Ordinal));
    }

    [Fact]
    public void Run_regularBackupsBroken_stopsBeforeTouchingAnything()
    {
        _backups.Settings = Settings;
        _backups.FailOn = "check";

        var run = () => Run(_token);

        run.Should().Throw<UpgradeException>().WithMessage("Regular backups do not work right now*check failed*Nothing was changed.");
        _docker.Steps.Should().BeEmpty();
    }

    // The new database runs either way, so the apps have to start too
    [Fact]
    public void Run_backupsCannotMove_startsTheAppsAndWarns()
    {
        _backups.Settings = Settings;
        _backups.FailOn = "upgrade stanza";

        var result = Run(_token);

        _docker.Steps[^1].Should().Be("start api nginx");
        _backups.Steps.Should().NotContain(step => step.StartsWith("archiving on", StringComparison.Ordinal) || step.StartsWith("full backup", StringComparison.Ordinal));
        result.Warnings.Should().ContainSingle().Which.Should().Match("Postgres 18 runs, but regular backups did not move*upgrade stanza failed*");
    }

    [Fact]
    public void Run_fullBackupFails_keepsTheUpgradeAndWarns()
    {
        _backups.Settings = Settings;
        _backups.FailOn = "full backup into 1";

        var result = Run(_token);

        result.ToVersion.Should().Be(18);
        result.Warnings.Should().ContainSingle().Which.Should().Match("*first full backup of it failed*");
    }

    [Fact]
    public void Run_composeFileWithoutBackupContainer_upgradesWithoutBackupSteps()
    {
        _backups.HasBackupContainer = false;

        Run(_token).Warnings.Should().BeEmpty();

        _backups.Steps.Should().BeEmpty();
    }

    private UpgradeResult Run(CancellationToken cancellationToken, Action<UpgradeStage>? onStage = null) =>
        Upgrade().Run(FakeBackupDocker.Local, onStage, cancellationToken);

    private DatabaseUpgrade Upgrade()
    {
        var folders = new BackupFolders { Default = Path.Combine(_root, "backups"), Work = Path.Combine(_root, "work"), FreeBytes = _ => long.MaxValue };

        return new DatabaseUpgrade(_docker, _backups, new DatabaseBackup(_backup, folders, TimeProvider.System), folders) { DisconnectTimeout = TimeSpan.Zero };
    }
}
