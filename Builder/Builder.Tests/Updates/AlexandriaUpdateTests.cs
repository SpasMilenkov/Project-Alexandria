using System.Runtime.Versioning;
using AwesomeAssertions;
using Builder.Catalog;
using Builder.Configuration;
using Builder.Updates;
using Builder.Updates.Models;
using Builder.Updates.Services;
using Builder.Workflow;
using NSubstitute;

namespace Builder.Tests.Updates;

public sealed class AlexandriaUpdateTests : IDisposable
{
    private readonly UpdateFixture _fixture = new();
    private readonly List<UpdateStage> _stages = [];

    private string Target => _fixture.Target;

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void Run_switchesInOrderAndOpensTheWebServerLast()
    {
        var result = Run();

        _fixture.Steps.Should().ContainInConsecutiveOrder(
            "validate", "build", "pull",
            "stop nginx-1", "stop api-1", "stop postgres-1 rabbitmq-1", "stop pgbackrest-1 garage-1",
            "copy db db-before-0.2.0", "copy queue queue-before-0.2.0",
            "validate", "start infrastructure");
        _fixture.Steps.IndexOf("start api").Should().BeLessThan(_fixture.Steps.IndexOf("start without nginx"));
        _fixture.Steps.IndexOf("check web server").Should().BeLessThan(_fixture.Steps.IndexOf("start all"));
        result.From.Should().Be("0.1.0");
        result.Warnings.Should().BeEmpty();
        _fixture.Folder.Read()!.Phase.Should().Be(UpdatePhase.Finished);
        _stages.Should().BeInAscendingOrder().And.NotContain(UpdateStage.GoingBack);

        var saved = InstallationLoader.ReadSaved(Target);
        saved.SourceRoot.Should().Be(Path.Combine(Target, "versions", "0.2.0", "Source"));
        saved.Stage.Should().Be("complete");
        File.Exists(Path.Combine(Target, "versions", "0.2.0", "Builder")).Should().BeTrue();
    }

    // A restart of the machine during the long build has to start the old version with its own files.
    [Fact]
    public void Run_whileBuilding_leavesTheInstalledFilesAlone()
    {
        Dictionary<string, string>? during = null;
        _fixture.Docker.OnStep = step =>
        {
            if (step == "build") during = _fixture.ReadSettings();
        };

        Run();

        during.Should().BeEquivalentTo(_fixture.Before);
        _fixture.Stack.BuiltFrom.Should().ContainSingle().Which.Should().Contain(Path.Combine("versions", "0.2.0", "Source"));
        Directory.Exists(_fixture.Folder.Staged).Should().BeFalse();
    }

    [Theory]
    [InlineData("validate")]
    [InlineData("build")]
    [InlineData("pull")]
    [InlineData("tag api-old")]
    public void Run_failureBeforeStopping_keepsTheOldVersionRunning(string step)
    {
        _fixture.Docker.FailOn = step;

        var error = Fail();

        error.Message.Should().Contain("failed").And.Contain("0.1.0 was not stopped and keeps running");
        _fixture.Steps.Should().NotContain(done => done.StartsWith("stop") || done.StartsWith("copy"));
        _fixture.ReadSettings().Should().BeEquivalentTo(_fixture.Before);
        _fixture.Folder.Read().Should().BeNull();
    }

    // The build took the names over, so the old files would otherwise start the new images.
    [Fact]
    public void Run_failedBuild_givesTheOldImagesTheirNamesBack()
    {
        _fixture.Docker.FailOn = "pull";

        Fail();

        _fixture.Steps.Should().Contain("tag alexandria-established-api:before-0.2.0 alexandria-established-api")
            .And.NotContain(done => done.Contains("dxflrs"));
    }

    [Theory]
    [InlineData("stop nginx", false)]
    [InlineData("stop postgres", false)]
    [InlineData("copy queue queue-before", false)]
    [InlineData("start infrastructure", true)]
    [InlineData("start api", true)]
    [InlineData("start without nginx", true)]
    [InlineData("check web server", true)]
    public void Run_failureAfterStopping_startsTheOldVersionWithItsOwnDataAndSettings(string step, bool changed)
    {
        _fixture.Docker.FailOn = step;

        var error = Fail();

        error.Message.Should().Contain("0.1.0 runs again with its data from before the update");
        _fixture.Steps.Should().Contain("start as written");
        _fixture.Steps.Contains("copy db-before-0.2.0 db").Should().Be(changed);
        _fixture.Steps.Should().NotContain("start all");
        _fixture.ReadSettings().Should().BeEquivalentTo(_fixture.Before);
        _fixture.Folder.Read().Should().BeNull();
        _stages.Should().EndWith([UpdateStage.GoingBack]);
    }

    [Fact]
    public void Run_serverKeepsCrashing_goesBack()
    {
        _fixture.Docker.Server.Enqueue(new ServerState { Status = "restarting", Health = "unhealthy", Restarts = 1 });

        Fail().Message.Should().Contain("server stopped while it was starting").And.Contain("0.1.0 runs again");
    }

    [Theory]
    [InlineData("build", "was not stopped and keeps running")]
    [InlineData("start api", "runs again with its data")]
    public void Run_cancelled_goesBackAnyway(string step, string outcome)
    {
        _fixture.Docker.OnStep = done =>
        {
            if (done == step) _fixture.Context.Cancellation.Cancel();
        };

        Fail().Message.Should().Contain("The update was cancelled.").And.Contain(outcome);

        _fixture.ReadSettings().Should().BeEquivalentTo(_fixture.Before);
    }

    [Fact]
    public void Run_failureWhileOpening_changesNothingBack()
    {
        _fixture.Docker.FailOn = "start all";

        Fail().Message.Should().Contain("nothing was put back");

        _fixture.Steps.Should().NotContain("start as written");
        _fixture.Folder.Unfinished()!.Phase.Should().Be(UpdatePhase.Opening);
    }

    [Fact]
    public void Run_addedServices_areRemovedWhenGoingBack()
    {
        _fixture.Docker.OnStep = step =>
        {
            if (step == "start infrastructure") _fixture.Docker.Containers.Add(FakeUpdateDocker.Container("lyrics-worker"));
        };
        _fixture.Docker.FailOn = "start api";

        Fail();

        _fixture.Steps.Should().Contain("remove lyrics-worker-1");
    }

    // Half a copy over the only complete one would lose the data for good.
    [Fact]
    public void Run_newVersionCannotBeStopped_replacesNoVolume()
    {
        _fixture.Docker.OnStep = step =>
        {
            if (step != "start api") return;

            _fixture.Docker.OnStep = null;
            _fixture.Docker.FailOn = "stop";

            throw new InvalidOperationException("The server did not start.");
        };

        Fail().Message.Should().Contain("did not fully work").And.Contain("db-before-0.2.0").And.Contain("previous-settings");

        _fixture.Steps.Should().NotContain("copy db-before-0.2.0 db").And.NotContain("start as written");
        _fixture.Folder.Unfinished()!.Phase.Should().Be(UpdatePhase.GoingBack);
    }

    [Fact]
    public void GoBack_repeatedAfterAProblem_worksFromTheRecordAlone()
    {
        Run_newVersionCannotBeStopped_replacesNoVolume();
        _fixture.Steps.Clear();

        _fixture.Update.GoBack(Target, _fixture.Folder.Unfinished()!, new UpdateProgress());

        _fixture.Steps.Should().ContainInOrder("copy db-before-0.2.0 db", "copy queue-before-0.2.0 queue", "start as written", "remove volume db-before-0.2.0");
        _fixture.ReadSettings().Should().BeEquivalentTo(_fixture.Before);
        _fixture.Folder.Read().Should().BeNull();
    }

    // People may have used the old version since it came back, so its data must not be replaced again
    [Theory]
    [InlineData("start as written")]
    [InlineData("systemctl start")]
    public void GoBack_repeatedAfterTheDataIsBack_onlyStartsTheOldVersion(string problem)
    {
        _fixture.InstallTimer();
        _fixture.Docker.OnStep = step =>
        {
            if (step == "start as written") _fixture.SystemdFails = problem == "systemctl start";

            if (step == problem) throw new InvalidOperationException("Not ready.");

            if (step == "start api") throw new InvalidOperationException("The server did not start.");
        };
        Fail().Message.Should().Contain("did not fully work");
        _fixture.Folder.Unfinished()!.Phase.Should().Be(UpdatePhase.Restored);
        _fixture.Docker.OnStep = null;
        _fixture.SystemdFails = false;
        _fixture.Steps.Clear();

        _fixture.Update.GoBack(Target, _fixture.Folder.Unfinished()!, new UpdateProgress());

        _fixture.Steps.Should().ContainInOrder("start as written", "systemctl start", "remove volume db-before-0.2.0")
            .And.NotContain(step => step.StartsWith("copy") || step.StartsWith("stop"));
        _fixture.Folder.Read().Should().BeNull();
    }

    // Cut off here, a repeat would otherwise look for copies that are gone
    [Fact]
    public void GoBack_removesTheCopiesOnlyOnceTheRecordNoLongerNeedsThem()
    {
        UpdatePhase? during = null;
        _fixture.Docker.FailOn = "start api";
        _fixture.Docker.OnStep = step =>
        {
            if (step == "remove volume db-before-0.2.0") during = _fixture.Folder.Read()!.Phase;
        };

        Fail();

        during.Should().Be(UpdatePhase.Restored);
    }

    // Half a copy can be what filled the disk, and then the old database could not start either
    [Fact]
    public void Run_copyFails_removesWhatWasCopiedBeforeTheOldVersionStarts()
    {
        _fixture.Docker.FailOn = "copy queue";

        Fail();

        _fixture.Steps.Should().ContainInOrder("remove volume db-before-0.2.0", "remove volume queue-before-0.2.0", "start as written");
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Run_recordCannotBeSavedOnceStopped_stillStartsTheOldVersion()
    {
        var versions = Path.Combine(Target, "versions");
        var writable = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        _fixture.Docker.OnStep = step =>
        {
            if (step.StartsWith("copy queue")) File.SetUnixFileMode(versions, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            if (step == "start as written") File.SetUnixFileMode(versions, writable);
        };
        _fixture.Docker.FailOn = "copy queue";

        Fail().Message.Should().Contain("0.1.0 runs again");

        _fixture.Folder.Read().Should().BeNull();
    }

    [Fact]
    public void Run_serviceThatNeverStops_startsTheUntouchedOldVersion()
    {
        _fixture.Docker.OnStep = step =>
        {
            if (step.StartsWith("stop api")) throw new InvalidOperationException("It does not stop.");
        };

        Fail().Message.Should().Contain("0.1.0 runs again");

        _fixture.Steps.Should().Contain("start as written").And.NotContain(step => step.StartsWith("copy"));
    }

    [Fact]
    public void GoBack_cutOffWhilePreparing_onlyGivesTheNamesAndTheTimerBack()
    {
        _fixture.InstallTimer();
        var record = Interrupt(UpdatePhase.Preparing);

        _fixture.Update.GoBack(Target, record, new UpdateProgress());

        _fixture.Steps.Should().Equal("tag api:before-0.2.0 api", "systemctl start", "untag api:before-0.2.0");
        _fixture.Folder.Read().Should().BeNull();
    }

    [Fact]
    public void Finish_cutOffWhileOpening_opensTheNewVersionWithoutTouchingData()
    {
        var record = InterruptOpening();

        _fixture.Update.Finish(_fixture.Context, record, new UpdateProgress());

        _fixture.Steps.Should().Contain("start all").And.NotContain(step => step.StartsWith("copy") || step.StartsWith("stop"));
        _fixture.Folder.Read()!.Phase.Should().Be(UpdatePhase.Finished);
    }

    // The command that turns archiving on again runs inside the database's container
    [Fact]
    public void Finish_everythingStopped_startsTheDatabaseBeforeItSendsChangesAgain()
    {
        var database = _fixture.Docker.Containers.FindIndex(container => container.Service == "postgres");
        _fixture.Docker.Containers[database] = _fixture.Docker.Containers[database] with { Running = false };
        var record = InterruptOpening("alexandria-local");

        _fixture.Update.Finish(_fixture.Context, record, new UpdateProgress());

        _fixture.Steps.Should().ContainInOrder("start infrastructure", "reload database", "start all");
    }

    // As after docker compose down
    [Fact]
    public void Finish_containersRemoved_createsThemAgain()
    {
        var containers = _fixture.Docker.Containers.ToArray();
        _fixture.Docker.Containers.Clear();
        _fixture.Docker.OnStep = step =>
        {
            if (step == "start infrastructure") _fixture.Docker.Containers.AddRange(containers);
        };

        _fixture.Update.Finish(_fixture.Context, InterruptOpening(), new UpdateProgress());

        _fixture.Steps.Should().ContainInOrder("start infrastructure", "start all");
        _fixture.Folder.Read()!.Phase.Should().Be(UpdatePhase.Finished);
    }

    // The page can stay open while another Builder finishes, and users have saved new data since
    [Theory]
    [InlineData(UpdatePhase.Finished)]
    [InlineData(UpdatePhase.Opening)]
    public void GoBack_updateWentOnMeanwhile_replacesNothing(UpdatePhase now)
    {
        var shown = Interrupt(UpdatePhase.Switching);
        _fixture.Folder.Save(shown with { Phase = now, Kept = true });

        var action = () => _fixture.Update.GoBack(Target, shown, new UpdateProgress());

        action.Should().Throw<UpdateException>().WithMessage("*in another window*");
        _fixture.Steps.Should().BeEmpty();
        _fixture.Folder.Read()!.Phase.Should().Be(now);
    }

    [Fact]
    public void Run_updatedMeanwhile_isRefusedBeforeTheKeptCopiesAreRemoved()
    {
        var plan = _fixture.Plan("0.3.0");
        Run();
        _fixture.Steps.Clear();

        var action = () => _fixture.Update.Run(_fixture.Context, plan, new UpdateProgress());

        action.Should().Throw<UpdateException>().WithMessage("*in another window*");
        _fixture.Steps.Should().BeEmpty();
    }

    // Setup refuses an unfinished update, so failing here would leave no way to correct the address
    [Fact]
    public void Run_addressCannotBeReached_finishesWithAWarning()
    {
        _fixture.Https.When(https => https.Verify(Arg.Any<InstallationConfig>(), Arg.Any<CancellationToken>()))
            .Do(_ => throw new InvalidOperationException("The address could not be verified."));

        var result = Run();

        result.Warnings.Should().ContainSingle().Which.Should().Contain("could not be verified").And.Contain("same settings folder");
        _fixture.Folder.Read()!.Phase.Should().Be(UpdatePhase.Finished);
        InstallationLoader.ReadSaved(Target).Stage.Should().Be("complete");
    }

    [Fact]
    public void Run_failureWhileOpening_startsTheDailyBackupAgain()
    {
        _fixture.InstallTimer();
        _fixture.Docker.FailOn = "start all";

        Fail();

        File.ReadAllText(Path.Combine(_fixture.UnitFolder, "alexandria-backup-alexandria-established.service"))
            .Should().Contain(Path.Combine(Target, "versions", "0.2.0", "Builder"));
    }

    // Its templates are still read while the new version is built
    [Fact]
    public void Run_releaseUnpackedInTheVersionsFolder_keepsIt()
    {
        var plan = _fixture.Plan();
        var unpacked = Path.Combine(Target, "versions", "alexandria-builder-0.2.0-linux-x64");
        Directory.CreateDirectory(Path.GetDirectoryName(unpacked)!);
        Directory.Move(plan.Release.Folder, unpacked);

        _fixture.Update.Run(_fixture.Context, plan with { Release = plan.Release with { Folder = unpacked } }, new UpdateProgress());

        Directory.Exists(Path.Combine(unpacked, "Templates")).Should().BeTrue();
    }

    [Fact]
    public void Run_lastUpdateCutOff_isRefusedUntilThatIsSettled()
    {
        var plan = _fixture.Plan();
        Interrupt(UpdatePhase.Switching);

        var action = () => _fixture.Update.Run(_fixture.Context, plan, new UpdateProgress());

        action.Should().Throw<UpdateException>().WithMessage("*was cut off*");
        _fixture.Steps.Should().BeEmpty();
    }

    // Sent before the new version stays, the same file names would clash after going back.
    [Fact]
    public void Run_regularBackups_holdsChangesUntilTheNewVersionStays()
    {
        _fixture.SetUpRegularBackups();

        Run();

        _fixture.Steps.IndexOf("hold changes").Should().BeGreaterThan(_fixture.Steps.IndexOf("copy queue queue-before-0.2.0"))
            .And.BeLessThan(_fixture.Steps.IndexOf("start infrastructure"));
        _fixture.Steps.IndexOf("reload database").Should().BeGreaterThan(_fixture.Steps.IndexOf("check web server")).And.BeLessThan(_fixture.Steps.IndexOf("start all"));
        _fixture.Backups.Steps.Should().Contain("full backup into 1").And.Contain("archiving on in postgres-1").And.EndWith("check");
    }

    [Fact]
    public void Run_regularBackupsAndAFailure_neverSendsTheNewVersionsChanges()
    {
        _fixture.SetUpRegularBackups();
        _fixture.Docker.FailOn = "start without nginx";

        Fail();

        _fixture.Backups.Steps.Should().NotContain(step => step.StartsWith("archiving"));
    }

    [Fact]
    public void Run_timer_isPausedAndThenStartsTheNewBuilder()
    {
        _fixture.InstallTimer();

        Run();

        _fixture.Steps.IndexOf("systemctl stop").Should().BeLessThan(_fixture.Steps.IndexOf("build"));
        File.ReadAllText(Path.Combine(_fixture.UnitFolder, "alexandria-backup-alexandria-established.service"))
            .Should().Contain(Path.Combine(Target, "versions", "0.2.0", "Builder"));
    }

    [Fact]
    public void Run_failureWithATimer_startsItAgain()
    {
        _fixture.InstallTimer();
        _fixture.Docker.FailOn = "build";

        Fail();

        _fixture.Steps.Should().Contain("systemctl start");
    }

    [Fact]
    public void Run_settingsEditedMeanwhile_goesBackInsteadOfOverwritingThem()
    {
        _fixture.Docker.OnStep = step =>
        {
            if (step == "build") File.AppendAllText(Path.Combine(Target, ".env"), "EDITED=yes\n");
        };

        Fail().Message.Should().Contain("changed after review");

        File.ReadAllText(Path.Combine(Target, ".env")).Should().Contain("EDITED=yes");
    }

    [Fact]
    public void Run_notEnoughSpace_stopsBeforeAnything()
    {
        var plan = _fixture.Plan() with { FreeBytes = 1 };

        var action = () => _fixture.Update.Run(_fixture.Context, plan, new UpdateProgress());

        action.Should().Throw<UpdateException>().WithMessage("Not enough free space*");
        _fixture.Steps.Should().BeEmpty();
    }

    [Fact]
    public void Run_spaceTakenByTheBuild_stopsBeforeClosingAlexandria()
    {
        _fixture.Docker.OnStep = step =>
        {
            if (step == "pull") _fixture.Docker.Free = 1;
        };

        Fail().Message.Should().Contain("Not enough free space").And.Contain("keeps running");
    }

    [Fact]
    public void Run_nextUpdate_removesWhatTheLastOneKept()
    {
        Run();
        _fixture.Steps.Clear();

        Run("0.3.0");

        _fixture.Steps.Should().StartWith(["remove volume db-before-0.2.0", "remove volume queue-before-0.2.0"])
            .And.Contain("untag alexandria-established-api:before-0.2.0");
        Directory.GetDirectories(Path.Combine(Target, "versions")).Select(Path.GetFileName)
            .Should().BeEquivalentTo("0.2.0", "0.3.0", "previous-settings");
    }

    [Fact]
    public void Run_changedFeatures_goBackWithTheRest()
    {
        _fixture.Context.Features.SetEnabled(FeatureCatalog.Lyrics.Id, true);
        _fixture.Docker.FailOn = "start api";

        Fail();

        InstallationLoader.ReadSaved(Target).Features.IsEnabled(FeatureCatalog.Lyrics.Id).Should().BeFalse();
    }

    private UpdateRecord Interrupt(UpdatePhase phase) => _fixture.Folder.Save(new UpdateRecord
    {
        Phase = phase, Project = UpdateFixture.Project, From = "0.1.0", To = "0.2.0", StartedAt = DateTimeOffset.UnixEpoch, HelperImage = "image",
        Services = ["nginx"], Images = [new KeptImage { Name = "api", KeptAs = "api:before-0.2.0", Id = "api-old" }], SchedulePaused = phase == UpdatePhase.Preparing,
    });

    private UpdateRecord InterruptOpening(string? heldStanza = null) =>
        _fixture.Folder.Save(Interrupt(UpdatePhase.Opening) with { To = BuilderVersion.Current, HeldStanza = heldStanza });

    private UpdateResult Run(string version = "0.2.0")
    {
        var plan = _fixture.Plan(version);

        return _fixture.Update.Run(_fixture.Context, plan, new UpdateProgress { OnStage = _stages.Add });
    }

    private UpdateException Fail() => ((Action)(() => Run())).Should().Throw<UpdateException>().Which;
}
