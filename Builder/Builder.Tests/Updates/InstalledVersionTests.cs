using AwesomeAssertions;
using Builder.Updates.Models;

namespace Builder.Tests.Updates;

public sealed class InstalledVersionTests
{
    private static readonly Version Builder = new(0, 2, 0);

    [Theory]
    [InlineData("0.1.0", "0.1.0", true)]
    [InlineData("0.2.0-test.abc1234", "0.2.0-test.abc1234", false)]
    [InlineData("0.3.0", "0.3.0", false)]
    // Recorded by Builders from before there were releases
    [InlineData("0.4.0", "before-0.1.0", true)]
    [InlineData("unknown", "before-0.1.0", true)]
    [InlineData("", "before-0.1.0", true)]
    public void Of_recordedVersion_tellsWhatIsOlder(string recorded, string label, bool older)
    {
        var installed = InstalledVersion.Of(recorded, Builder);

        installed.Label.Should().Be(label);
        installed.IsOlderThan(Builder).Should().Be(older);
    }

    [Fact]
    public void Of_draftNumberOnceItIsARelease_countsAsTheRelease() =>
        InstalledVersion.Of("0.4.0", new Version(0, 5, 0)).Number.Should().Be(new Version(0, 4, 0));
}
