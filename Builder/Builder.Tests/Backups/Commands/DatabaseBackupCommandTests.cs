using AwesomeAssertions;
using Builder.Backups.Commands;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.SystemCheck;
using Builder.Tests.Backups.PgBackRest;
using NSubstitute;

namespace Builder.Tests.Backups.Commands;

public sealed class DatabaseBackupCommandTests : IDisposable
{
    private static readonly AlexandriaDatabase Dev = FakeBackupDocker.Local with { ContainerId = "2", Project = "alexandria-dev" };

    private readonly string _root = Directory.CreateTempSubdirectory("builder-backup-command-").FullName;
    private readonly ISystemChecker _checker = Substitute.For<ISystemChecker>();
    private readonly FakeBackupDocker _docker = new();
    private readonly FakePgBackRestDocker _pgBackRest = new();
    private readonly StringWriter _output = new();
    private readonly StringWriter _errors = new();

    public DatabaseBackupCommandTests() => _checker.GetDockerContextError().Returns((string?)null);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_oneDatabase_needsNoProject()
    {
        Run(new BackupRequest()).Should().Be(0);

        _output.ToString().Should().Contain("Backup saved and tested: ").And.Contain("3 rows in 2 tables").And.Contain("Uploaded files are not included");
        _errors.ToString().Should().BeEmpty();
    }

    [Fact]
    public void Run_severalDatabases_asksForAProjectInsteadOfGuessing()
    {
        _docker.Databases = [Dev, FakeBackupDocker.Local];

        Run(new BackupRequest()).Should().Be(1);

        _errors.ToString().Should().Contain("--project").And.Contain("alexandria-dev, alexandria-local");
        _docker.Dumps.Should().Be(0);
    }

    [Fact]
    public void Run_chosenProject_isTheOneBackedUp()
    {
        _docker.Databases = [Dev, FakeBackupDocker.Local];

        Run(new BackupRequest { Project = "alexandria-dev" }).Should().Be(0);

        Directory.GetDirectories(Path.Combine(_root, "backups")).Should().ContainSingle()
            .Which.Should().Contain("alexandria-dev-");
    }

    [Fact]
    public void Run_regularBackupNotSetUp_saysWhere()
    {
        Run(new BackupRequest { Kind = BackupKind.Full }).Should().Be(1);

        _errors.ToString().Should().Contain("not set up");
    }

    [Fact]
    public void Run_stoppedDatabase_failsWithItsReason()
    {
        _docker.Databases = [FakeBackupDocker.Local with { Running = false }];

        Run(new BackupRequest()).Should().Be(1);

        _errors.ToString().Should().Contain("not running");
    }

    private int Run(BackupRequest request)
    {
        var folders = new BackupFolders
        {
            Default = Path.Combine(_root, "backups"),
            Work = Path.Combine(_root, "work"),
            FreeBytes = _ => long.MaxValue,
        };

        return new DatabaseBackupCommand(_checker, _docker, folders, TimeProvider.System, new RegularBackup(_pgBackRest))
            .Run(request, _output, _errors, TestContext.Current.CancellationToken);
    }
}
