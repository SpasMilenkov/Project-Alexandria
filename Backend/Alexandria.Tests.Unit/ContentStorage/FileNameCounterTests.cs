using Alexandria.Services.Storage.Content;
using AwesomeAssertions;

namespace Alexandria.Tests.Unit.ContentStorage;

public class FileNameCounterTests
{
    [Theory]
    [InlineData("photo.jpg", "photo", ".jpg")]
    [InlineData("archive.tar.gz", "archive.tar", ".gz")]
    [InlineData("README", "README", "")]
    [InlineData(".env", ".env", "")]
    public void Split_separatesTheLastExtension(string fileName, string stem, string extension)
    {
        FileNameCounter.Split(fileName).Should().Be((stem, extension));
    }

    [Fact]
    public void FirstFree_freeName_isKept()
    {
        FileNameCounter.FirstFree("photo", ".jpg", new HashSet<string> { "other.jpg" })
            .Should().Be("photo.jpg");
    }

    [Fact]
    public void FirstFree_takenNames_countUpIgnoringCase()
    {
        var taken = new HashSet<string> { "Photo.JPG", "photo 2.jpg" };

        FileNameCounter.FirstFree("photo", ".jpg", taken).Should().Be("photo 3.jpg");
    }

    [Fact]
    public void FirstFree_noExtension_putsTheCounterAtTheEnd()
    {
        FileNameCounter.FirstFree("Attachments", string.Empty, new HashSet<string> { "Attachments" })
            .Should().Be("Attachments 2");
    }
}
