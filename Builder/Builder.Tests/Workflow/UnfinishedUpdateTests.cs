using AwesomeAssertions;
using Builder.Docker;
using Builder.Tests.Support;
using Builder.Tests.UI.Screens;
using Builder.UI.Shell;
using Builder.UI.Shell.Screens;
using Builder.Updates.Models;
using Builder.Updates.Services;
using Builder.Workflow;
using NSubstitute;

namespace Builder.Tests.Workflow;

[Collection(nameof(StaticConsoleTests))]
public sealed class UnfinishedUpdateTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("builder-unfinished-update-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    // Setting it up again would go on with half an update, and going back later would undo what was saved since
    [Theory]
    [InlineData(UpdatePhase.Switching)]
    [InlineData(UpdatePhase.Opening)]
    public void SelectTarget_updateWasCutOff_neverLoadsTheInstallation(UpdatePhase phase)
    {
        TargetDirScreenTests.CreateSource(_root);
        new UpdateFolder(_root).Save(new UpdateRecord
        {
            Phase = phase, Project = "p", From = "0.1.0", To = "0.2.0", StartedAt = DateTimeOffset.UnixEpoch, HelperImage = "image", Services = [],
        });
        var flow = new MainFlow(Substitute.For<IDockerService>());
        flow.Context.SourcePathDraft = _root;
        flow.Context.TargetPathDraft = _root;

        // Source, settings folder and their review, then away from the update and from the folder screen
        var keys = new FakeKeys().Enter().Enter().Enter().Press(ConsoleKey.Escape).Press(ConsoleKey.Escape);
        using var harness = new ShellHarness(keys, flow.Context);

        flow.SelectTarget(harness.Shell).Should().Be(ScreenOutcome.Back);

        harness.Output.Should().Contain("was not finished");
        flow.Context.InspectedTarget.Should().BeNull();
    }
}
