using AwesomeAssertions;
using Builder.Updates.Models;
using Builder.Updates.Services;

namespace Builder.Tests.Updates;

public sealed class ReleaseNotesTests
{
    // scripts/release/notes.sh puts the date behind the version
    private static readonly string[] Changelog = ["# Changelog", "", "## 0.3.0 - 2026-12-20", "- Third", "", "## 0.2.0", "- Second", "", "## 0.1.0", "- First"];

    [Fact]
    public void Since_installedVersion_showsOnlyWhatIsNewer() =>
        ReleaseNotes.Since(Changelog, new InstalledVersion { Label = "0.1.0", Number = new Version(0, 1, 0) })
            .Should().Equal("## 0.3.0 - 2026-12-20", "- Third", "", "## 0.2.0", "- Second", "");

    [Fact]
    public void Since_beforeTheFirstRelease_showsEverything() =>
        ReleaseNotes.Since(Changelog, new InstalledVersion { Label = "before-0.1.0" }).Should().Contain("- First").And.NotContain("# Changelog");
}
