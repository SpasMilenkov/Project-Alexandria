using Alexandria.Repositories.Copying;
using AwesomeAssertions;

namespace Alexandria.Tests.Unit.Storage;

public class CopyNamesTests
{
    [Theory]
    [InlineData("song.mp3", true, "song.mp3")]
    [InlineData("Photos", false, "Photos")]
    public void FirstFree_freeName_isKept(string name, bool keepExtension, string expected)
    {
        CopyNames.FirstFree(name, new HashSet<string> { "other" }, keepExtension).Should().Be(expected);
    }

    [Fact]
    public void FirstFree_takenFile_numbersBeforeTheExtension()
    {
        var taken = new HashSet<string> { "song.mp3", "song (2).mp3" };

        CopyNames.FirstFree("song.mp3", taken, keepExtension: true).Should().Be("song (3).mp3");
    }

    [Fact]
    public void FirstFree_takenFolderWithADot_numbersTheWholeName()
    {
        CopyNames.FirstFree("v1.2", new HashSet<string> { "v1.2" }, keepExtension: false).Should().Be("v1.2 (2)");
    }

    [Fact]
    public void FirstFree_takenDotfile_numbersAfterIt()
    {
        CopyNames.FirstFree(".env", new HashSet<string> { ".env" }, keepExtension: true).Should().Be(".env (2)");
    }

    [Fact]
    public void FirstFree_takenNameAtTheLengthLimit_staysWithinIt()
    {
        var name = new string('a', 251) + ".mp3";

        var copy = CopyNames.FirstFree(name, new HashSet<string> { name }, keepExtension: true);

        copy.Should().HaveLength(255).And.EndWith(" (2).mp3");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(9)]
    public void FirstFree_takenLongNameWithAnEarlyDot_staysWithinTheLimit(int stemLength)
    {
        var name = new string('a', stemLength) + "." + new string('b', 254 - stemLength);

        var copy = CopyNames.FirstFree(name, new HashSet<string> { name }, keepExtension: true);

        copy.Should().HaveLength(255).And.Contain(" (2)").And.NotBe(name);
    }
}