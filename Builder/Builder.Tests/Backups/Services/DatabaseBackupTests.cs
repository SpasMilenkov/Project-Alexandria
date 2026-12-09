using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text.Json;
using AwesomeAssertions;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.Services;

namespace Builder.Tests.Backups.Services;

public sealed class DatabaseBackupTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("builder-backup-").FullName;
    private readonly FakeBackupDocker _docker = new();
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    private string Destination => Path.Combine(_root, "backups");
    private string Work => Path.Combine(_root, "work");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_matchingRestore_savesCheckedPrivateBackup()
    {
        var result = Run("Before Postgres 18");

        Path.GetFileName(result.Folder).Should().StartWith("alexandria-local-").And.EndWith("-before-postgres-18");
        result.Rows.Should().Be(3);
        result.Tables.Should().Be(2);
        Directory.GetFiles(result.Folder).Select(Path.GetFileName).Should().BeEquivalentTo("database.tar", "README.txt", "SHA256SUMS");

        foreach (var line in File.ReadAllLines(Path.Combine(result.Folder, "SHA256SUMS")))
        {
            var parts = line.Split("  ");
            Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(result.Folder, parts[1])))).Should().Be(parts[0]);
        }

        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(result.Folder).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.GetUnixFileMode(Path.Combine(result.Folder, "database.tar")).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        var entries = ReadArchive(result.Folder);
        entries["database.dump"].Should().Equal("PGDMP-test"u8.ToArray());
        var manifest = JsonSerializer.Deserialize(entries["manifest.json"], BackupJsonContext.Default.BackupManifest)!;
        manifest.Name.Should().Be("Before Postgres 18");
        manifest.LatestMigration.Should().Be("20261201_Latest");
        manifest.Tables.Should().BeEquivalentTo(_docker.Snapshot.Tables);
        WorkIsClean();
    }

    [Fact]
    public void Run_restoredRowsDiffer_savesNothing()
    {
        _docker.Restored = FakeBackupDocker.With(("public.Files", 2), ("public.Tags", 0));

        var run = () => Run();

        run.Should().Throw<BackupException>().WithMessage("*public.Files: 3 rows in the database, 2 rows in the copy*");
        Directory.GetFileSystemEntries(Destination).Should().BeEmpty();
        WorkIsClean();
    }

    [Fact]
    public void Run_tableMissingFromTheRestore_savesNothing()
    {
        _docker.Restored = FakeBackupDocker.With(("public.Files", 3));

        var run = () => Run();

        run.Should().Throw<BackupException>().WithMessage("*public.Tags: 0 rows in the database, missing in the copy*");
    }

    [Fact]
    public void Run_cancelledDuringTheTest_savesNothing()
    {
        using var cancellation = new CancellationTokenSource();
        _docker.OnTestRestore = cancellation.Cancel;

        var run = () => CreateSut().Run(FakeBackupDocker.Local, null, Destination, null, cancellation.Token);

        run.Should().Throw<OperationCanceledException>();
        Directory.GetFileSystemEntries(Destination).Should().BeEmpty();
        WorkIsClean();
    }

    [Fact]
    public void Run_whileAnotherRuns_isRefused()
    {
        Exception? second = null;
        _docker.OnTestRestore = () => second = Record.Exception(() => Run());

        Run();

        second.Should().BeOfType<BackupException>().Which.Message.Should().Contain("already running");
        _docker.Dumps.Should().Be(1);
    }

    [Fact]
    public void Run_afterAKilledRun_removesOnlyItsLeftovers()
    {
        var work = Directory.CreateDirectory(Path.Combine(Work, "run-killed")).FullName;
        var partial = Directory.CreateDirectory(Path.Combine(Destination, $".alexandria-partial-{Environment.MachineName}-{Guid.NewGuid():N}")).FullName;
        var otherMachine = Directory.CreateDirectory(Path.Combine(Destination, $".alexandria-partial-{Environment.MachineName}-2-{Guid.NewGuid():N}")).FullName;
        var earlier = Directory.CreateDirectory(Path.Combine(Destination, "alexandria-local-20260101T000000Z")).FullName;

        Run();

        Directory.Exists(work).Should().BeFalse();
        Directory.Exists(partial).Should().BeFalse();
        Directory.Exists(otherMachine).Should().BeTrue();
        Directory.Exists(earlier).Should().BeTrue();
        _docker.LeftoverRemovals.Should().Be(1);
    }

    // A missing folder is most likely an unplugged drive
    [Fact]
    public void Run_missingChosenFolder_isNotCreated()
    {
        var missing = Path.Combine(_root, "usb-drive");

        var run = () => CreateSut().Run(FakeBackupDocker.Local, null, missing, null, _token);

        run.Should().Throw<BackupException>().WithMessage("*does not exist*");
        Directory.Exists(missing).Should().BeFalse();
        _docker.Dumps.Should().Be(0);
    }

    [Fact]
    public void Run_tooLittleSpaceForDocker_stopsBeforeDumping()
    {
        _docker.Facts = _docker.Facts with { DockerFreeBytes = 1000 };

        var run = () => Run();

        run.Should().Throw<BackupException>().WithMessage("Not enough free space*");
        _docker.Dumps.Should().Be(0);
    }

    [Fact]
    public void Run_sameDiskAsTheDatabase_warns()
    {
        _docker.Facts = _docker.Facts with { DataPath = _root };

        Run().Warnings.Should().ContainSingle(warning => warning.Contains("same disk"));
    }

    private BackupResult Run(string? name = null) => CreateSut().Run(FakeBackupDocker.Local, name, Destination, null, _token);

    private DatabaseBackup CreateSut() =>
        new(_docker, new BackupFolders { Default = Destination, Work = Work, FreeBytes = _ => long.MaxValue }, TimeProvider.System);

    private void WorkIsClean() => Directory.GetDirectories(Work).Should().BeEmpty();

    private static Dictionary<string, byte[]> ReadArchive(string folder)
    {
        var entries = new Dictionary<string, byte[]>();
        using var reader = new TarReader(File.OpenRead(Path.Combine(folder, "database.tar")));

        while (reader.GetNextEntry(copyData: true) is { } entry)
        {
            using var content = new MemoryStream();
            entry.DataStream!.CopyTo(content);
            entries[entry.Name] = content.ToArray();
        }

        return entries;
    }
}
