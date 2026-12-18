using AwesomeAssertions;
using Builder.Updates;
using Builder.Updates.Services;

namespace Builder.Tests.Updates;

public sealed class ReleaseFeedTests
{
    private const string Commit = FakeReleases.Commit;
    private static readonly string Sha256 = new('a', 64);

    [Fact]
    public void FindNewest_manifest_namesTheReleaseAndItsArchive()
    {
        var releases = new FakeReleases();
        releases.Serve("release-manifest.json", () => new StringContent(Manifest(notes: "https://example.com/changes")));

        var release = Feed(releases, FakeReleases.Root).FindNewest(CancellationToken.None);

        release.Number.Should().Be(new Version(0, 3, 0));
        release.Archive.Should().Be(new Uri(FakeReleases.Root + "builder.tar.gz"));
        release.Notes.Should().Be(new Uri("https://example.com/changes"));
        releases.Requests.Should().ContainSingle().Which.Headers.Should().BeEmpty();
    }

    // As v0.1.0 was published
    [Fact]
    public void Read_withoutNotes_isStillARelease() => ReleaseFeed.Read(Manifest(), new Uri(FakeReleases.Root)).Notes.Should().BeNull();

    [Theory]
    [InlineData("../../etc", "builder.tar.gz")]
    [InlineData("0.3.0", "../builder.tar.gz")]
    [InlineData("0.3.0", "https://elsewhere.example/builder.tar.gz")]
    [InlineData("next", "builder.tar.gz")]
    public void Read_namesThatAreUnsafeInAPath_areRefused(string version, string file)
    {
        var action = () => ReleaseFeed.Read(Manifest(version, file), new Uri(FakeReleases.Root));

        action.Should().Throw<UpdateException>().WithMessage("*did not answer with a release this Builder understands.");
    }

    [Fact]
    public void Read_signInPageOfANetwork_isNoRelease()
    {
        var action = () => ReleaseFeed.Read("<html>Welcome to the hotel</html>", new Uri(FakeReleases.Root));

        action.Should().Throw<UpdateException>();
    }

    [Fact]
    public void FindNewest_noRelease_saysWhoWasAsked()
    {
        var action = () => Feed(new FakeReleases(), FakeReleases.Root).FindNewest(CancellationToken.None);

        action.Should().Throw<UpdateException>().WithMessage("releases.example could not be asked*404*");
    }

    [Theory]
    [InlineData("http://releases.example/")]
    [InlineData("releases.example")]
    public void FindNewest_unprotectedAddress_isRefused(string address)
    {
        var releases = new FakeReleases();
        var action = () => Feed(releases, address).FindNewest(CancellationToken.None);

        action.Should().Throw<UpdateException>().WithMessage("*https://*");
        releases.Requests.Should().BeEmpty();
    }

    private static ReleaseFeed Feed(FakeReleases releases, string address) => new(new HttpClient(releases), address);

    private static string Manifest(string version = "0.3.0", string file = "builder.tar.gz", string notes = "") =>
        $$"""{"version":"{{version}}","commit":"{{Commit}}",{{(notes.Length == 0 ? "" : $"\"notes\":\"{notes}\",")}}"builder":{"file":"{{file}}","sha256":"{{Sha256}}"},"images":[]}""";
}
