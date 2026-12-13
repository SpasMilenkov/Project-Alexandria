using AwesomeAssertions;
using Builder.Tests.Support;
using Builder.UI.Shell;
using Builder.UI.Shell.Screens;
using Builder.UI.Shell.Sidebar;
using Spectre.Console;
using Xunit;

namespace Builder.Tests.UI;

[Collection(nameof(StaticConsoleTests))]
public class ShellTaskTests
{
    [Fact]
    public void BeginTask_takesOverTheStepsAndSidebar_andHandsThemBackWhenDisposed()
    {
        using var harness = new ShellHarness(new FakeKeys());
        var installerSidebar = new SidebarModel();

        harness.Shell.SetSidebar(installerSidebar);
        harness.Shell.RunAll(
        [
            ("Welcome", shell =>
            {
                using (var task = shell.BeginTask("Restore the database", ["Database", "Confirm", "Restore"]))
                {
                    task.Step("Confirm");
                    task.Fact("Stack", "alexandria-local");

                    shell.StepTitles.Should().Equal("Database", "Confirm", "Restore");
                    shell.StepIndex.Should().Be(2);
                    shell.TotalSteps.Should().Be(3);
                    shell.ScreenTitle.Should().Be("Confirm");
                    shell.CurrentSidebar.Should().NotBeSameAs(installerSidebar);
                    shell.CurrentSidebar.ShowFeatures.Should().BeFalse();
                    shell.CurrentSidebar.Stats.Should().ContainSingle(stat => stat.Label == "Stack" && stat.Value == "alexandria-local");
                }

                shell.StepTitles.Should().Equal("Welcome", "Features");
                shell.StepIndex.Should().Be(1);
                shell.TotalSteps.Should().Be(2);
                shell.ScreenTitle.Should().Be("Welcome");
                shell.CurrentSidebar.Should().BeSameAs(installerSidebar);

                return ScreenOutcome.Abort;
            }),
            ("Features", _ => ScreenOutcome.Continue),
        ]);

        installerSidebar.Stats.Should().BeEmpty();
    }

    [Fact]
    public void Steps_keepsTheCurrentStepWhenTheNewListHasIt()
    {
        using var harness = new ShellHarness(new FakeKeys());
        using var task = harness.Shell.BeginTask("Set up regular backups", ["Database", "Start or recover", "Folder", "Copies"]);

        task.Step("Start or recover");
        task.Steps(["Database", "Start or recover", "Folder", "Bucket", "Passphrase"]);

        harness.Shell.StepIndex.Should().Be(2);
        harness.Shell.TotalSteps.Should().Be(5);
        task.Current.Should().Be("Start or recover");
    }

    [Fact]
    public void Step_unknownName_isAMistakeInTheScreen()
    {
        using var harness = new ShellHarness(new FakeKeys());
        using var task = harness.Shell.BeginTask("Back up the database", ["Database"]);

        task.Invoking(t => t.Step("Nowhere")).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Fact_sameLabel_replacesTheValue()
    {
        using var harness = new ShellHarness(new FakeKeys());
        using var task = harness.Shell.BeginTask("Set up regular backups", []);

        task.Fact("Change files", "16 MB", StatTone.Warning);
        task.Fact("Change files", "1 MB");

        harness.Shell.CurrentSidebar.Stats.Should().ContainSingle()
            .Which.Should().Be(new SidebarStat { Label = "Change files", Value = "1 MB" });
    }

    [Fact]
    public void Sidebar_longValue_keepsItsEndAndLeavesOutInstallerFeatures()
    {
        using var harness = new ShellHarness(new FakeKeys());
        var model = new SidebarModel { ShowFeatures = false };

        model.Stats.Add(new SidebarStat { Label = "Folder", Value = "/mnt/external-drive/alexandria/backups-for-home" });
        harness.Context.FeaturesSelected = true;

        harness.Console.Write(SidebarView.Build(model, harness.Context, ["Database", "Folder"], 2, 30, 20));

        harness.Output.Should().Contain("…dria/backups-for-home").And.NotContain("/mnt/external");
        harness.Output.Should().NotContain("●").And.NotContain("○");
    }
}
