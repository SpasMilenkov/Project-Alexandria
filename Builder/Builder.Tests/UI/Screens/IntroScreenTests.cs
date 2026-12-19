using AwesomeAssertions;
using Builder.Preferences;
using Builder.Tests.Support;
using Builder.Tests.Updates;
using Builder.UI.Shell;
using Builder.UI.Shell.Screens;
using Builder.UI.Theming;
using Builder.Updates.Services;
using Builder.Workflow;

namespace Builder.Tests.UI.Screens;

[Collection(nameof(StaticConsoleTests))]
public class IntroScreenTests : IDisposable
{
    private readonly string _prefsDirectory = Path.Combine(
        Path.GetTempPath(), "builder-intro-tests", Guid.NewGuid().ToString("N"));

    public static TheoryData<ThemeDefinition> AllThemes => new(Themes.All);

    [Fact]
    public void Run_setupSelected_continues()
    {
        using var h = new ShellHarness(new FakeKeys().Enter()); // menu: first item

        var outcome = IntroScreen.Run(h.Shell, UiPreferencesStore.Save);

        outcome.Should().Be(ScreenOutcome.Continue);
    }

    [Fact]
    public void Run_production_isShownButTheCursorPassesOverIt()
    {
        string? savedId = null;

        // Down from setup skips the dimmed production line and lands on the look
        using var h = new ShellHarness(new FakeKeys().Down().Enter().Press(ConsoleKey.Escape).Enter());

        var outcome = IntroScreen.Run(h.Shell, id => { savedId = id; return true; });

        outcome.Should().Be(ScreenOutcome.Continue);
        h.Output.Should().Contain("Production deployment · coming soon").And.Contain("Choose a look");
        savedId.Should().BeNull();
    }

    [Fact]
    public void Run_groupsTheChoicesByWhoTheyAreFor()
    {
        using var h = new ShellHarness(new FakeKeys().Enter());

        IntroScreen.Run(h.Shell, UiPreferencesStore.Save, backUpDatabase: _ => { });

        var output = h.Output;
        var firstTime = output.IndexOf("First time here?", StringComparison.Ordinal);
        var running = output.IndexOf("Already running Alexandria?", StringComparison.Ordinal);
        var installer = output.IndexOf("This installer", StringComparison.Ordinal);

        firstTime.Should().BeGreaterThan(-1);
        running.Should().BeGreaterThan(firstTime);
        output.IndexOf("Back up now", StringComparison.Ordinal).Should().BeGreaterThan(running);
        installer.Should().BeGreaterThan(output.IndexOf("Back up now", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Run_newerVersion_isNamedUntilTheCheckIsSwitchedOff()
    {
        var saved = new List<bool>();
        var updates = new UpdateNotice(_ => new FakeReleases().Release, new Version(0, 2, 0), _ => false, true, value =>
        {
            saved.Add(value);

            return true;
        });
        await updates.Start(CancellationToken.None);

        // Past the update and the look to the last entry, then set up
        using var h = new ShellHarness(new FakeKeys().Down().Down().Down().Enter().Enter());

        IntroScreen.Run(h.Shell, UiPreferencesStore.Save, updateAlexandria: _ => { }, updates: updates);

        h.Output.Should().Contain("UPDATE AVAILABLE").And.Contain("Alexandria 0.3.0").And.Contain("● 0.3.0").And.Contain("Stop looking for new versions");
        h.Output[h.Output.LastIndexOf("What would you like to do?", StringComparison.Ordinal)..].Should().Contain("Look for new versions");
        saved.Should().Equal(false);
    }

    [Fact]
    public void Run_updateHandedOver_closesTheWizard()
    {
        using var h = new ShellHarness(new FakeKeys().Down().Enter());

        IntroScreen.Run(h.Shell, UiPreferencesStore.Save, updateAlexandria: shell => shell.Context.Handover = new BuilderHandover("Builder", []))
            .Should().Be(ScreenOutcome.Abort);
    }

    [Fact]
    public void Run_withoutUpkeepTools_leavesOutTheirSection()
    {
        using var h = new ShellHarness(new FakeKeys().Enter());

        IntroScreen.Run(h.Shell, UiPreferencesStore.Save);

        h.Output.Should().NotContain("Already running Alexandria?");
    }

    [Fact]
    public void Run_changeLook_persistsSelection_thenReturnsToMenu()
    {
        string? savedId = null;

        using var h = new ShellHarness(new FakeKeys()
            .Down().Enter()      // menu: change look -> picker opens on current
            .Down().Enter()      // picker: switch to Aurora, save, back to menu
            .Enter());           // menu: set up

        // Start from Papyrus so the first Down lands on Aurora
        Theme.Use(Themes.Papyrus);

        Func<string, bool> saver = id => { savedId = id; return true; };

        var outcome = IntroScreen.Run(h.Shell, saver);

        outcome.Should().Be(ScreenOutcome.Continue);
        savedId.Should().Be("aurora");
        Theme.Active.Id.Should().Be("aurora");
    }

    [Fact]
    public void Run_dPressed_opensTheGpuCheck_thenReturnsToMenu()
    {
        var opened = 0;
        using var h = new ShellHarness(new FakeKeys().Press(ConsoleKey.D, 'd').Enter());

        var outcome = IntroScreen.Run(h.Shell, UiPreferencesStore.Save, _ => opened++);

        outcome.Should().Be(ScreenOutcome.Continue);
        opened.Should().Be(1);
        h.Output.Should().Contain("video GPU check");
    }

    [Fact]
    public void Run_backupSelected_opensIt_thenReturnsToMenu()
    {
        var opened = 0;
        using var h = new ShellHarness(new FakeKeys().Down().Enter().Enter());

        var outcome = IntroScreen.Run(h.Shell, UiPreferencesStore.Save, backUpDatabase: _ => opened++);

        outcome.Should().Be(ScreenOutcome.Continue);
        opened.Should().Be(1);
    }

    [Fact]
    public void Run_upgradeSelected_opensIt_belowTheBackup()
    {
        var opened = 0;
        using var h = new ShellHarness(new FakeKeys().Down().Down().Enter().Enter());

        IntroScreen.Run(h.Shell, UiPreferencesStore.Save, backUpDatabase: _ => { }, upgradeDatabase: _ => opened++)
            .Should().Be(ScreenOutcome.Continue);

        opened.Should().Be(1);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_prefsDirectory, recursive: true);
        }
        catch
        {
            // temp cleanup is best effort
        }
    }
}
