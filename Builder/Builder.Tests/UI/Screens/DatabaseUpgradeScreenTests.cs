using AwesomeAssertions;
using Builder.Backups.Files;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.Services;
using Builder.SystemCheck;
using Builder.Tests.Backups;
using Builder.Tests.Backups.PgBackRest;
using Builder.Tests.Support;
using Builder.Tests.Upgrades;
using Builder.UI.Shell.Screens;
using Builder.Upgrades.Services;
using NSubstitute;

namespace Builder.Tests.UI.Screens;

[Collection(nameof(StaticConsoleTests))]
public sealed class DatabaseUpgradeScreenTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("builder-upgrade-screen-").FullName;
    private readonly ISystemChecker _checker = Substitute.For<ISystemChecker>();
    private readonly FakeBackupDocker _backup = new();
    private readonly FakeUpgradeDocker _docker;
    private readonly FakePgBackRestDocker _backups = new();

    public DatabaseUpgradeScreenTests()
    {
        _checker.GetDockerContextError().Returns((string?)null);
        _docker = new FakeUpgradeDocker(_backup);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_confirmed_upgradesAndSaysHowToRemoveTheOldVolume()
    {
        var output = Run(new FakeKeys().Enter().Enter().Enter());

        _docker.Steps.Should().Contain("switch");
        output.Should().Contain("Database upgraded").And.Contain("docker volume rm");
    }

    [Fact]
    public void Run_confirmed_walksItsOwnStepsAndHandsTheFrameBack()
    {
        using var h = new ShellHarness(new WaitOnlyKeys(new FakeKeys().Enter().Enter().Enter()));

        RunIn(h);

        h.Output.Should().Contain("Confirm  2/4").And.Contain("Upgrade  3/4").And.Contain("Done  4/4");
        h.Shell.TotalSteps.Should().Be(0);
        h.Shell.ScreenTitle.Should().BeEmpty();
    }

    [Fact]
    public void Run_backupsLeftOnTheOldVersion_showsOnlyTheMoveSteps()
    {
        _backups.Settings = new BackupSettings { Stanza = "alexandria-local", LocalEncrypted = false, S3 = false, SetUpAt = DateTimeOffset.UnixEpoch };
        _backups.Archiving = false;

        var output = Run(new FakeKeys().Enter().Enter().Enter());

        output.Should().Contain("Move backups  2/3").And.Contain("Done  3/3").And.NotContain("Confirm  2/");
    }

    [Fact]
    public void Run_notConfirmed_changesNothing()
    {
        Run(new FakeKeys().Enter().Down().Enter());

        _docker.Steps.Should().BeEmpty();
    }

    [Fact]
    public void Run_failed_showsTheReason()
    {
        _docker.FailOn = "restore";

        Run(new FakeKeys().Enter().Enter().Enter()).Should().Contain("The upgrade did not finish").And.Contain("restore failed");
    }

    [Fact]
    public void Run_backupsLeftOnTheOldVersion_offersToMoveThemInsteadOfUpgrading()
    {
        _backups.Settings = new BackupSettings { Stanza = "alexandria-local", LocalEncrypted = false, S3 = false, SetUpAt = DateTimeOffset.UnixEpoch };
        _backups.Archiving = false;

        var output = Run(new FakeKeys().Enter().Enter().Enter());

        _docker.Steps.Should().BeEmpty();
        _backups.Steps.Should().Contain("upgrade stanza");
        output.Should().Contain("Regular backups moved");
    }

    private string Run(FakeKeys keys)
    {
        using var h = new ShellHarness(new WaitOnlyKeys(keys));

        RunIn(h);

        return h.Output;
    }

    private void RunIn(ShellHarness h)
    {
        var folders = new BackupFolders { Default = Path.Combine(_root, "backups"), Work = Path.Combine(_root, "work"), FreeBytes = _ => long.MaxValue };

        DatabaseUpgradeScreen.Run(h.Shell, _checker, _backup,
            new DatabaseUpgrade(_docker, _backups, new DatabaseBackup(_backup, folders, TimeProvider.System), folders));
        h.Shell.Context.CancelledMessage.Should().BeNull();
    }
}
