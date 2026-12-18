using AwesomeAssertions;
using Builder.Updates;
using Builder.Updates.Models;
using Builder.Updates.Services;

namespace Builder.Tests.Updates;

public sealed class UpdateNoticeTests
{
    private readonly AvailableRelease _release = new FakeReleases().Release;
    private int _asked;

    [Theory]
    [InlineData("0.2.0", false, true)]
    [InlineData("0.2.0", true, false)]
    [InlineData("0.3.0", false, false)]
    [InlineData("0.4.0", false, false)]
    public async Task Start_namesOnlyAVersionThatIsNew(string current, bool installed, bool expected)
    {
        var notice = Notice(Version.Parse(current), installed: installed);

        await notice.Start(CancellationToken.None);

        (notice.Newer is not null).Should().Be(expected);
    }

    [Fact]
    public async Task Start_withoutANetwork_staysSilent()
    {
        var notice = new UpdateNotice(_ => throw new UpdateException("No network"), new Version(0, 2, 0), _ => false, true, _ => true);

        await notice.Start(CancellationToken.None);

        notice.Newer.Should().BeNull();
    }

    [Theory]
    [InlineData("0.2.0", false)]
    [InlineData(null, true)]
    public async Task Start_switchedOffOrFromACheckout_asksNobody(string? current, bool enabled)
    {
        await Notice(current is null ? null : Version.Parse(current), enabled: enabled).Start(CancellationToken.None);

        _asked.Should().Be(0);
    }

    [Fact]
    public async Task Switch_off_hidesTheVersionAndIsSaved()
    {
        bool? saved = null;
        var notice = Notice(new Version(0, 2, 0), save: value => { saved = value; return true; });
        await notice.Start(CancellationToken.None);

        notice.Switch(CancellationToken.None).Should().BeTrue();

        notice.Newer.Should().BeNull();
        saved.Should().BeFalse();
    }

    private UpdateNotice Notice(Version? current, bool installed = false, bool enabled = true, Func<bool, bool>? save = null) => new(_ =>
    {
        _asked++;

        return _release;
    }, current, _ => installed, enabled, save ?? (_ => true));
}
