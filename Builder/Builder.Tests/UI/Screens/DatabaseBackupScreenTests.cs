using AwesomeAssertions;
using Builder.Backups.Files;
using Builder.SystemCheck;
using Builder.Tests.Backups;
using Builder.Tests.Support;
using Builder.UI.Shell.Screens;
using NSubstitute;

namespace Builder.Tests.UI.Screens;

[Collection(nameof(StaticConsoleTests))]
public sealed class DatabaseBackupScreenTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("builder-backup-screen-").FullName;
    private readonly ISystemChecker _checker = Substitute.For<ISystemChecker>();
    private readonly FakeBackupDocker _docker = new();

    public DatabaseBackupScreenTests() => _checker.GetDockerContextError().Returns((string?)null);

    private string Destination => Path.Combine(_root, "backups");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_acceptedDefaults_savesTheBackupAndSaysWhatItCovers()
    {
        var output = Run(new FakeKeys()
            .Enter()    // database
            .Enter()    // no name
            .Enter()    // default folder
            .Enter());  // result

        Directory.GetDirectories(Destination).Should().ContainSingle();
        output.Should().Contain("Backup saved and tested").And.Contain("Uploaded files are not included");
    }

    [Fact]
    public void Run_withoutRegularBackups_countsItsOwnStepsWithoutTheKind()
    {
        var output = Run(new FakeKeys().Enter().Enter().Enter().Enter());

        output.Should().Contain("Name  2/5").And.Contain("Folder  3/5").And.Contain("Done  5/5");
        output.Should().NotContain("Kind  ").And.NotContain("Welcome");
    }

    [Fact]
    public void Run_stoppedDatabase_isListedButNotBackedUp()
    {
        _docker.Databases = [FakeBackupDocker.Local with { Running = false }];

        var output = Run(new FakeKeys().Enter().Enter());

        output.Should().Contain("alexandria-local (not running)").And.Contain("Start it first");
        _docker.Dumps.Should().Be(0);
    }

    [Fact]
    public void Run_failedTest_showsTheReasonInsteadOfASuccess()
    {
        _docker.Restored = FakeBackupDocker.With(("public.Files", 1), ("public.Tags", 0));

        var output = Run(new FakeKeys().Enter().Enter().Enter().Enter());

        output.Should().Contain("No backup was made").And.NotContain("Backup saved and tested");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Run_escapeOnAnyQuestion_leavesWithoutABackup(int answered)
    {
        var keys = new FakeKeys();

        for (var i = 0; i < answered; i++) keys.Enter();

        Run(keys.Press(ConsoleKey.Escape));

        _docker.Dumps.Should().Be(0);
    }

    private string Run(FakeKeys keys)
    {
        using var h = new ShellHarness(new WaitOnlyKeys(keys));
        var folders = new BackupFolders { Default = Destination, Work = Path.Combine(_root, "work"), FreeBytes = _ => long.MaxValue };

        DatabaseBackupScreen.Run(h.Shell, _checker, _docker, folders, TimeProvider.System);
        h.Shell.TakeEscape().Should().BeFalse();

        return h.Output;
    }
}
