using AwesomeAssertions;
using Builder.Workflow;

namespace Builder.Tests.Workflow;

public sealed class SourceVersionCheckTests : IDisposable
{
    private const string Commit = "65e9b0ef1d2c3b4a5f60718293a4b5c6d7e8f901";
    private const string OtherCommit = "0123456789abcdef0123456789abcdef01234567";

    private readonly string _source = Path.Combine(Path.GetTempPath(), "builder-source-version-" + Guid.NewGuid().ToString("N"));

    public SourceVersionCheckTests() => Directory.CreateDirectory(_source);

    public void Dispose() => Directory.Delete(_source, recursive: true);

    private void Write(string relativePath, string content)
    {
        var path = Path.Combine(_source, relativePath);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    [Fact]
    public void Validate_buildWithoutCommit_acceptsAnySource()
    {
        SourceVersionCheck.Validate(_source, "0.1.0", commit: null).Should().BeNull();
    }

    [Fact]
    public void Validate_matchingVersionAndCommit_passes()
    {
        Write("VERSION", "0.1.0\n");
        Write(".git/HEAD", Commit + "\n");

        SourceVersionCheck.Validate(_source, "0.1.0", Commit).Should().BeNull();
    }

    [Fact]
    public void Validate_sourceDownloadWithoutGit_comparesTheVersionFileOnly()
    {
        Write("VERSION", "0.1.0\n");

        SourceVersionCheck.Validate(_source, "0.1.0", Commit).Should().BeNull();
    }

    [Fact]
    public void Validate_gitCommitCannotBeRead_isRefusedWithTheConversionCommand()
    {
        Write("VERSION", "0.1.0\n");
        // What git leaves in HEAD for a reftable repository, whatever is checked out
        Write(".git/HEAD", "ref: refs/heads/.invalid\n");

        SourceVersionCheck.Validate(_source, "0.1.0", Commit).Should().Contain("could not be read").And.Contain("refs migrate --ref-format=files");
    }

    [Fact]
    public void Validate_sourceOlderThanTheFirstRelease_isRefusedWithTheCheckoutCommand()
    {
        SourceVersionCheck.Validate(_source, "0.1.0", Commit).Should().Contain("no VERSION file").And.Contain("checkout v0.1.0");
    }

    [Fact]
    public void Validate_otherVersion_isRefused()
    {
        Write("VERSION", "0.2.0\n");

        SourceVersionCheck.Validate(_source, "0.1.0", Commit).Should().Contain("holds 0.2.0").And.Contain("checkout v0.1.0");
    }

    [Fact]
    public void Validate_sameVersionAtAnotherCommit_isRefused()
    {
        Write("VERSION", "0.1.0\n");
        Write(".git/HEAD", OtherCommit + "\n");

        SourceVersionCheck.Validate(_source, "0.1.0", Commit).Should().Contain(OtherCommit[..12]).And.Contain("checkout v0.1.0");
    }
}
