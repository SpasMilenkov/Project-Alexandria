using AwesomeAssertions;
using Builder.Catalog;
using Builder.Common;
using Builder.SystemCheck;
using Builder.Tests.Backups;
using Builder.Tests.Support;
using Builder.Tests.Updates;
using Builder.UI.Shell;
using Builder.UI.Shell.Screens;
using Builder.Updates;
using Builder.Updates.Models;
using Builder.Updates.Services;
using Builder.Workflow;
using NSubstitute;

namespace Builder.Tests.UI.Screens;

[Collection(nameof(StaticConsoleTests))]
public sealed class UpdateScreenTests : IDisposable
{
    private readonly UpdateFixture _fixture = new();
    private readonly FakeBackupDocker _databases = new();
    private Func<AvailableRelease> _findNewest = () => new FakeReleases("0.2.0").Release;
    private FakeReleases _releases = new();
    private BuilderHandover? _handover;
    private bool _worked;

    public UpdateScreenTests()
    {
        _databases.Databases = [FakeBackupDocker.Local with { ContainerId = "postgres-1", Project = UpdateFixture.Project, Folder = _fixture.Target }];
        _fixture.Checker.GetDockerContextError().Returns((string?)null);
        _fixture.Checker.IsDockerInstalled().Returns(true);
        _fixture.Checker.IsDockerComposeInstalled().Returns(true);
        _fixture.Checker.IsDockerBuildxInstalled().Returns(true);
        _fixture.Checker.IsDockerDaemonRunning().Returns(true);
        _fixture.Checker.GetSystemResources().Returns(new SystemResources { CpuCores = 8, TotalMemoryMb = 65536, DockerAvailableDiskMb = 100_000 });
    }

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void Run_sameSettings_updatesAfterOneConfirmation()
    {
        // Installation, same settings, system check, update now, result
        var output = Run(new FakeKeys().Enter().Enter().Enter().Enter().Enter());

        output.Should().Contain("From 0.1.0 to 0.2.0").And.Contain("Alexandria 0.2.0 is running").And.Contain("Settings that change");
        _worked.Should().BeTrue();
        _fixture.Folder.Read()!.Phase.Should().Be(UpdatePhase.Finished);
    }

    [Fact]
    public void Run_newerVersionAvailable_isDownloadedAndGoesOnFromHere()
    {
        _findNewest = () => _releases.Release;

        var output = Run(new FakeKeys().Enter().Enter());

        output.Should().Contain("Alexandria 0.3.0 is available");
        _worked.Should().BeTrue();
        _fixture.Steps.Should().BeEmpty();
        _handover!.Executable.Should().Be(Path.Combine(_fixture.Folder.ForVersion("0.3.0"), "Builder"));
        _handover.Arguments.Should().Equal("--update", "--settings", _fixture.Target);
    }

    [Fact]
    public void Run_newerVersionAvailable_canStillUseThisBuilder()
    {
        _findNewest = () => _releases.Release;

        Run(new FakeKeys().Enter().Down().Enter().Enter().Enter().Enter().Enter()).Should().Contain("Alexandria 0.2.0 is running");

        _handover.Should().BeNull();
    }

    [Fact]
    public void Run_downloadFails_saysWhyAndStaysHere()
    {
        _releases = new FakeReleases(withSource: false);
        _findNewest = () => _releases.Release;

        Run(new FakeKeys().Enter().Enter().Enter()).Should().Contain("is not complete");

        _worked.Should().BeFalse();
        _handover.Should().BeNull();
    }

    [Fact]
    public void Run_newestVersionUnknown_updatesToThisBuildersVersion()
    {
        _findNewest = () => throw new UpdateException("No network.");

        Run(new FakeKeys().Enter().Enter().Enter().Enter().Enter()).Should().Contain("could not be checked").And.Contain("Alexandria 0.2.0 is running");
    }

    // An older Builder does not know the steps of the one that began it
    [Fact]
    public void Run_cutOffUpdateOfANewerBuilder_isLeftToThatBuilder()
    {
        Interrupt(UpdatePhase.Switching, to: "0.3.0");
        var builder = Path.Combine(_fixture.Folder.ForVersion("0.3.0"), "Builder");
        Directory.CreateDirectory(Path.GetDirectoryName(builder)!);
        File.WriteAllText(builder, "binary");

        Run(new FakeKeys().Enter());

        _handover!.Executable.Should().Be(builder);
        _fixture.Steps.Should().BeEmpty();
    }

    [Fact]
    public void Run_changedSettings_areListedBeforeTheUpdate()
    {
        var output = Run(new FakeKeys().Enter().Down().Enter().Enter().Enter().Enter(), settings: shell =>
        {
            shell.Context.Features.SetEnabled(FeatureCatalog.Lyrics.Id, true);
            _fixture.Stack.Services = ServiceCatalog.Resolve(shell.Context.Features).ServiceIds.ToArray();

            return ScreenOutcome.Continue;
        });

        output.Should().Contain("On, was off").And.Contain("Alexandria 0.2.0 is running");
        InstallationLoader.ReadSaved(_fixture.Target).Features.IsEnabled(FeatureCatalog.Lyrics.Id).Should().BeTrue();
    }

    [Fact]
    public void Run_notConfirmed_changesNothingAndIsNoFailure()
    {
        Run(new FakeKeys().Enter().Enter().Enter().Down().Enter().Down().Down().Enter());

        _fixture.Steps.Should().BeEmpty();
        _fixture.ReadSettings().Should().BeEquivalentTo(_fixture.Before);
        _worked.Should().BeTrue();
    }

    [Fact]
    public void Run_failed_showsWhyAndWhatRunsNow()
    {
        _fixture.Docker.FailOn = "start api";

        var output = Run(new FakeKeys().Enter().Enter().Enter().Enter().Enter());

        output.Should().Contain("The update did not finish").And.Contain("start api failed.");
        _worked.Should().BeFalse();
    }

    [Fact]
    public void Run_cutOffWhileSwitching_offersToPutTheOldVersionBack()
    {
        Interrupt(UpdatePhase.Switching);

        var output = Run(new FakeKeys().Enter().Enter().Enter());

        output.Should().Contain("Put the previous version back").And.Contain("0.1.0 runs again");
        _fixture.Steps.Should().Contain("start as written");
        _fixture.Folder.Read().Should().BeNull();
    }

    // As after docker compose down, which the docs say keeps the data
    [Fact]
    public void Run_cutOffAndContainersRemoved_canStillBePutBack()
    {
        Interrupt(UpdatePhase.Switching);
        _databases.Databases = [];

        Run(new FakeKeys().Enter().Enter(), folder: _fixture.Target).Should().Contain("0.1.0 runs again");
    }

    [Fact]
    public void Run_containersRemovedWithoutAnUnfinishedUpdate_saysToStartAlexandria()
    {
        _databases.Databases = [];

        Run(new FakeKeys().Enter(), folder: _fixture.Target).Should().Contain("were not found in Docker");
        _worked.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Run_puttingBack_warnsWhenItReplacesData(bool kept)
    {
        Interrupt(UpdatePhase.Switching, kept);

        var output = Run(new FakeKeys().Enter().Down().Enter());

        output.Contains("Before you put it back").Should().Be(kept);
        _fixture.Steps.Should().BeEmpty();
    }

    // Pressing Enter on it would move the installation to another address
    [Fact]
    public void Run_addressTypedEarlier_isNotOfferedForThisInstallation()
    {
        string? draft = null;

        Run(new FakeKeys().Enter().Down().Enter().Down().Down().Enter(), draft: "192.168.0.50", settings: shell =>
        {
            draft = shell.Context.PublicHostDraft;

            return ScreenOutcome.Abort;
        });

        draft.Should().BeNull();
    }

    [Fact]
    public void Run_systemCheckBlockedOnce_isNoFailureAfterTheUpdate()
    {
        _fixture.Checker.IsDockerBuildxInstalled().Returns(false, true);
        using var h = new ShellHarness(new WaitOnlyKeys(new FakeKeys().Enter().Enter().Enter().Enter().Enter().Enter().Enter()));

        Screen(null, true).Run(h.Shell).Should().BeTrue();

        h.Output.Should().Contain("Docker Buildx plugin unavailable").And.Contain("Alexandria 0.2.0 is running");
        h.Context.ShouldAbort.Should().BeFalse();
    }

    // Versions from before 0.1.0 have no number, but had everything 0.1.0 came with
    [Theory]
    [InlineData(null, "0.1.0", false)]
    [InlineData(null, "0.2.0", true)]
    [InlineData("0.1.0", "0.2.0", true)]
    [InlineData("0.2.0", "0.2.0", false)]
    public void IsNew_onlyForWhatTheInstalledVersionDidNotHave(string? installed, string since, bool expected) =>
        UpdateScreen.IsNew(new InstallFeature { Id = "x", Label = "X", Description = "X", Cost = "X", Since = since },
            new InstalledVersion { Label = "x", Number = installed is null ? null : Version.Parse(installed) }).Should().Be(expected);

    [Fact]
    public void Run_oldVersionIsBackButNotStarted_offersOnlyToStartIt()
    {
        Interrupt(UpdatePhase.Restored);

        Run(new FakeKeys().Enter().Enter().Enter()).Should().Contain("Start the previous version").And.Contain("0.1.0 runs again");
    }

    [Fact]
    public void Run_withoutARelease_saysWhereToGetOne()
    {
        var output = Run(new FakeKeys().Enter().Enter(), release: false);

        output.Should().Contain("Download the newest release");
        _worked.Should().BeFalse();
    }

    [Fact]
    public void Run_notSetUpWithTheBuilder_isLeftAlone()
    {
        _databases.Databases = [FakeBackupDocker.Local with { Folder = "/srv/handmade" }];

        Run(new FakeKeys().Enter().Enter()).Should().Contain("not set up with the Builder");
    }

    // The wizard behind it must not go on with this installation's settings or account
    [Fact]
    public void Run_left_givesTheWizardItsOwnChoicesBack()
    {
        using var h = new ShellHarness(new WaitOnlyKeys(new FakeKeys().Enter().Enter().Enter().Down().Enter().Down().Down().Enter()));
        var config = h.Context.Config;

        Screen(null, true).Run(h.Shell);

        h.Context.Config.Should().BeSameAs(config);
        h.Context.InspectedTarget.Should().BeNull();
        h.Context.CancelledMessage.Should().BeNull();
    }

    private void Interrupt(UpdatePhase phase, bool kept = false, string to = "0.2.0") => _fixture.Folder.Save(new UpdateRecord
    {
        Phase = phase, Project = UpdateFixture.Project, From = "0.1.0", To = to, StartedAt = DateTimeOffset.UnixEpoch, HelperImage = "image",
        Services = ["nginx", "api", "pgbackrest", "postgres", "rabbitmq", "garage"], Kept = kept,
    });

    private string Run(FakeKeys keys, Func<Shell, ScreenOutcome>? settings = null, bool release = true, string? folder = null, string? draft = null)
    {
        using var h = new ShellHarness(new WaitOnlyKeys(keys));
        h.Context.PublicHostDraft = draft;
        _worked = Screen(settings, release).Run(h.Shell, folder);
        _handover = h.Context.Handover;

        return h.Output;
    }

    private UpdateScreen Screen(Func<Shell, ScreenOutcome>? settings, bool release)
    {
        var folder = _fixture.Release("0.2.0");
        Directory.CreateDirectory(Path.Combine(folder.Folder, "Templates", "Local", "docker-compose"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Templates", "Local", "docker-compose", "storage.yml.template"),
            Path.Combine(folder.Folder, "Templates", "Local", "docker-compose", "storage.yml.template"), overwrite: true);
        WriteSourceFiles(folder.Source);
        _fixture.Stack.Services = ServiceCatalog.Resolve(new FeatureSelection()).ServiceIds.ToArray();

        return new UpdateScreen(_fixture.Checker, _databases, _fixture.Stack, _fixture.Credentials, new ResourceCalculator(),
            new UpdateCheck(_fixture.Stack, _fixture.Docker, _fixture.Backups), _fixture.Update, release ? folder : null,
            _ => settings is null ? [] : [settings], _ => _findNewest(), new ReleaseDownload(new HttpClient(_releases), new ProcessRunner()));
    }

    private static void WriteSourceFiles(string source)
    {
        var features = new FeatureSelection();
        features.SetEnabled(FeatureCatalog.Lyrics.Id, true);

        foreach (var file in ServiceCatalog.Resolve(features).RequiredSourceFiles.Select(file => Path.Combine(source, file)).Where(file => !File.Exists(file)))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "fixture");
        }
    }
}
