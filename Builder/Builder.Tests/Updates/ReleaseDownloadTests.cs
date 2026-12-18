using AwesomeAssertions;
using Builder.Common;
using Builder.Updates;
using Builder.Updates.Models;
using Builder.Updates.Services;

namespace Builder.Tests.Updates;

public sealed class ReleaseDownloadTests : IDisposable
{
    private readonly string _settings = Directory.CreateTempSubdirectory("builder-download-").FullName;

    public void Dispose() => Directory.Delete(_settings, recursive: true);

    [Fact]
    public void Run_release_endsUpInTheVersionsFolderReadyToStart()
    {
        var messages = new List<string>();

        var folder = Run(new FakeReleases(), messages.Add);

        folder.Should().Be(Path.Combine(_settings, "versions", "0.3.0"));
        File.Exists(Path.Combine(folder, "Source", "VERSION")).Should().BeTrue();
        File.GetUnixFileMode(Path.Combine(folder, "Builder")).Should().HaveFlag(UnixFileMode.UserExecute);
        messages.Should().Contain(message => message.StartsWith("Downloading Alexandria 0.3.0…") && message.Contains(" of "));
        Versions().Should().Equal("0.3.0", "update.lock");
    }

    [Fact]
    public void Run_again_replacesWhatIsThere()
    {
        var folder = Run(new FakeReleases());
        File.WriteAllText(Path.Combine(folder, "stray"), "x");

        Run(new FakeReleases());

        File.Exists(Path.Combine(folder, "stray")).Should().BeFalse();
    }

    [Fact]
    public void Run_otherChecksum_isRefused()
    {
        var releases = new FakeReleases();

        Fails(releases, releases.Release with { Sha256 = new string('0', 64) }).Should().Contain("checksum").And.Contain(UpdateText.NothingChanged);
    }

    [Theory]
    [InlineData(false, "The connection was reset.")]
    [InlineData(true, "stopped sending")]
    public void Run_connectionBreaks_saysSo(bool silent, string expected)
    {
        var releases = new FakeReleases();
        releases.Serve(Path.GetFileName(releases.Release.Archive.LocalPath), () => new StreamContent(new BreakingStream(silent)));

        Fails(releases, stallTimeout: TimeSpan.FromMilliseconds(200)).Should().Contain(expected).And.Contain(UpdateText.NothingChanged);
    }

    [Theory]
    [InlineData("#!/bin/sh\necho 'GLIBC_9.99 not found' >&2\nexit 1\n", "GLIBC_9.99 not found")]
    [InlineData("#!/bin/sh\necho 0.1.0 other\n", "0.1.0 other")]
    [InlineData("#!/no/such/shell\n", "cannot be started here")]
    public void Run_builderThatDoesNotWorkHere_isRefused(string script, string expected) =>
        Fails(new FakeReleases(script: script)).Should().Contain(expected).And.Contain(UpdateText.NothingChanged);

    [Fact]
    public void Run_withoutItsSource_isRefused() => Fails(new FakeReleases(withSource: false)).Should().Contain("not complete");

    [Fact]
    public void Run_unfinishedUpdate_comesFirst()
    {
        new UpdateFolder(_settings).Save(new UpdateRecord
        {
            Phase = UpdatePhase.Switching, Project = "alexandria", From = "0.1.0", To = "0.2.0", StartedAt = DateTimeOffset.UnixEpoch, HelperImage = "image", Services = [],
        });

        var action = () => Run(new FakeReleases());

        action.Should().Throw<UpdateException>().WithMessage(UpdateText.SettleFirst);
    }

    private string Fails(FakeReleases releases, AvailableRelease? release = null, TimeSpan? stallTimeout = null)
    {
        var action = () => Run(releases, release: release, stallTimeout: stallTimeout);
        var message = action.Should().Throw<UpdateException>().Which.Message;
        Versions().Should().Equal("update.lock");

        return message;
    }

    private string Run(FakeReleases releases, Action<string>? tell = null, AvailableRelease? release = null, TimeSpan? stallTimeout = null) =>
        new ReleaseDownload(new HttpClient(releases), new ProcessRunner()) { StallTimeout = stallTimeout ?? TimeSpan.FromSeconds(30) }
            .Run(release ?? releases.Release, _settings, tell ?? (_ => { }), CancellationToken.None);

    private string?[] Versions() =>
        Directory.EnumerateFileSystemEntries(Path.Combine(_settings, "versions")).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray();
}
