using AwesomeAssertions;
using Builder.Configuration;
using Builder.Workflow;

namespace Builder.Tests.Workflow;

public sealed class UpdateRedirectTests
{
    [Theory]
    [InlineData("0.1.0", "complete", true, false, true)]
    // Finished once, then a repair failed: its data is still there
    [InlineData("0.1.0", "artifacts-ready", true, false, true)]
    [InlineData("0.1.0", "complete", false, false, true)]
    [InlineData("9.0.0", "complete", true, false, false)]
    // Never finished installing, so setup can simply go on
    [InlineData("0.1.0", "infrastructure-started", false, false, false)]
    // From before the settings had a version; a repair adopts those first
    [InlineData("0.1.0", "complete", true, true, false)]
    public void NeedsUpdate_onlyForAnOlderInstallationThatWasFinishedOnce(string version, string stage, bool hasSummary, bool legacy, bool expected) =>
        MainFlow.NeedsUpdate(new InstallationInspection
        {
            SavedConfiguration = new InstallationConfig { InstallerVersion = version, Stage = stage }, HasEnvironment = true, IsLegacy = legacy,
        }, hasSummary, new Version(9, 0, 0)).Should().Be(expected);
}
