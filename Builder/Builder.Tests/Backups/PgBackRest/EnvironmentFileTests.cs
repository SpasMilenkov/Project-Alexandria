using AwesomeAssertions;
using Builder.Backups;
using Builder.Backups.PgBackRest.Services;

namespace Builder.Tests.Backups.PgBackRest;

public sealed class EnvironmentFileTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("builder-env-file-").FullName;

    private string Path => System.IO.Path.Combine(_root, ".env");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Set_existingVariable_replacesOnlyItsLineAndKeepsTheMode()
    {
        // The env file holds passwords, which is why its mode matters, and Windows has none.
        if (OperatingSystem.IsWindows()) return;

        File.WriteAllText(Path, "# comment\nPGBACKREST_REPOSITORY=/old\nOTHER=\"x\"\n");
        File.SetUnixFileMode(Path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        EnvironmentFile.Set(Path, "PGBACKREST_REPOSITORY", "/new folder");

        File.ReadAllText(Path).Should().Be("# comment\nPGBACKREST_REPOSITORY='/new folder'\nOTHER=\"x\"\n");
        File.GetUnixFileMode(Path).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        EnvironmentFile.Read(Path, "PGBACKREST_REPOSITORY").Should().Be("/new folder");
    }

    [Fact]
    public void Read_missingFileOrVariable_isNull()
    {
        EnvironmentFile.Read(Path, "PGBACKREST_REPOSITORY").Should().BeNull();

        File.WriteAllText(Path, "OTHER=1\n");

        EnvironmentFile.Read(Path, "PGBACKREST_REPOSITORY").Should().BeNull();
    }

    [Fact]
    public void Set_quoteInThePath_isRefused()
    {
        var set = () => EnvironmentFile.Set(Path, "PGBACKREST_REPOSITORY", "/it's");

        set.Should().Throw<BackupException>();
        File.Exists(Path).Should().BeFalse();
    }
}
