using AwesomeAssertions;
using Builder.Workflow;

namespace Builder.Tests.Workflow;

public sealed class InstallationLoaderTests
{
    // After an update the folder screen still offers the checkout the installation was set up from
    [Theory]
    [InlineData("/checkout", "/settings/versions/0.2.0/Source", "/settings/versions/0.2.0/Source")]
    [InlineData("/matching", "/settings/versions/0.2.0/Source", "/matching")]
    [InlineData("/checkout", "/gone", "/checkout")]
    [InlineData("/checkout", null, "/checkout")]
    public void ChooseSource_takesTheSavedOneOnlyWhenTheChosenOneCannotBeUsed(string chosen, string? saved, string expected) =>
        InstallationLoader.ChooseSource(chosen, saved, source => source is "/checkout" or "/gone" ? "Another version." : null).Should().Be(expected);
}
