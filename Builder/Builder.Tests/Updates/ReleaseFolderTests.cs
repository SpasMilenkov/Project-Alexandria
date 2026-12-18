using AwesomeAssertions;
using Builder.Updates.Services;

namespace Builder.Tests.Updates;

public sealed class ReleaseFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("builder-release-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void CopyTo_replacesAnUnfinishedCopyAndKeepsPermissions()
    {
        var release = Create();
        var script = Path.Combine(release.Source, "scripts", "run.sh");
        Directory.CreateDirectory(Path.GetDirectoryName(script)!);
        File.WriteAllText(script, "run");

        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        var destination = Path.Combine(_root, "versions", "0.2.0");
        Directory.CreateDirectory(destination);
        Directory.CreateDirectory(destination + ".partial");
        File.WriteAllText(Path.Combine(destination, "leftover"), "old");

        var copy = release.CopyTo(destination, CancellationToken.None);

        File.Exists(Path.Combine(destination, "leftover")).Should().BeFalse();
        Directory.Exists(destination + ".partial").Should().BeFalse();
        File.ReadAllText(copy.Executable).Should().Be("binary");
        var copied = Path.Combine(copy.Source, "scripts", "run.sh");

        if (!OperatingSystem.IsWindows()) File.GetUnixFileMode(copied).Should().HaveFlag(UnixFileMode.UserExecute);
    }

    // Opened from the folder the installation keeps, copying onto itself would delete the release
    [Fact]
    public void CopyTo_itself_leavesItAlone()
    {
        var release = Create();

        release.CopyTo(release.Folder, CancellationToken.None).Should().Be(release);

        File.Exists(release.Executable).Should().BeTrue();
    }

    private ReleaseFolder Create()
    {
        var release = new ReleaseFolder { Folder = Path.Combine(_root, "download"), Label = "0.2.0", Number = new Version(0, 2, 0), Commit = "abc" };
        Directory.CreateDirectory(release.Source);
        Directory.CreateDirectory(Path.Combine(release.Folder, "Templates", "Local"));
        File.WriteAllText(release.Executable, "binary");

        return release;
    }
}
