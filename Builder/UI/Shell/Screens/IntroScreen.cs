using Builder.Configuration;
using Builder.Preferences;
using Builder.UI.Shell.Input;
using Builder.UI.Shell.Screens.Components;
using Builder.UI.Theming;
using Builder.Updates.Models;
using Builder.Updates.Services;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens;

// Entry screen: wordmark and main menu. The look can also change anytime
// with T; the menu entry adds a side-by-side preview. Theme persistence
// arrives as a parameter so tests inject a scratch store.
public static class IntroScreen
{
    private const string SetUp = "Set up Alexandria on this machine";
    private const string Production = "Production deployment · coming soon";
    private const string Update = "Update Alexandria";
    private const string SetUpBackups = "Set up regular backups";
    private const string BackUp = "Back up now";
    private const string Restore = "Restore the database";
    private const string Upgrade = "Upgrade the database";
    private const string ChangeLook = "Change the look";
    private const string StopChecking = "Stop looking for new versions";
    private const string StartChecking = "Look for new versions";

    // Reached with its key only, so it is not one of the listed choices
    private const string GpuCheck = "Check the video GPU";

    // Grouped by who comes here for what, so a first install never sits among upkeep jobs
    private static readonly ChoiceSection NewInstall = new()
    {
        Title = "First time here?",
        Subtitle = "Install Alexandria on this computer, step by step.",
        Color = () => Theme.Active.Ac,
    };

    private static readonly ChoiceSection Existing = new()
    {
        Title = "Already running Alexandria?",
        Subtitle = "Keep its data safe and bring it up to date.",
        Color = () => Theme.Active.As,
    };

    private static readonly ChoiceSection Installer = new()
    {
        Title = "This installer",
        Color = () => Theme.Active.Mu,
    };

    // The terminal keeps its own background, so a look is made for one kind of it
    private static readonly ChoiceSection DarkLooks = new()
    {
        Title = "For a dark terminal",
        Color = () => Theme.Active.Ac,
    };

    private static readonly ChoiceSection LightLooks = new()
    {
        Title = "For a light terminal",
        Color = () => Theme.Active.As,
    };

    public static ScreenOutcome Run(
        Shell shell,
        Func<string, bool>? saveTheme = null,
        Action<Shell>? checkVideoGpu = null,
        Action<Shell>? backUpDatabase = null,
        Action<Shell>? upgradeDatabase = null,
        Action<Shell>? setUpBackups = null,
        Action<Shell>? restoreDatabase = null,
        Action<Shell>? updateAlexandria = null,
        Func<string?>? findNotice = null,
        UpdateNotice? updates = null)
    {
        var tools = new List<string> { SetUp, Production };

        if (updateAlexandria is not null) tools.Add(Update);
        if (setUpBackups is not null) tools.Add(SetUpBackups);
        if (backUpDatabase is not null) tools.Add(BackUp);
        if (restoreDatabase is not null) tools.Add(Restore);
        if (upgradeDatabase is not null) tools.Add(Upgrade);

        tools.Add(ChangeLook);

        while (true)
        {
            List<string> choices = [.. tools];

            if (updates is { Available: true }) choices.Add(updates.Enabled ? StopChecking : StartChecking);

            var rows = new List<IRenderable>
            {
                Views.Banner(),
                Views.Note("Pick what to do. Each one asks before it changes anything."),
                Views.Blank(),
            };

            // Looked up again each time, since the tool that was just open may have settled it.
            if (findNotice?.Invoke() is { } notice)
            {
                rows.Add(Views.WarningPanel(notice));
                rows.Add(Views.Blank());
            }
            else if (updates is not null)
            {
                // The answer can arrive while the menu is already open
                rows.Add(new ThemedView(() => NewVersion(updates.Newer)));
            }

            var header = new Rows(rows);

            var choice = Widgets.AskSingleSelect(
                shell,
                header,
                "What would you like to do?",
                choices,
                c => c,
                detailFor: Describe,
                shortcut: checkVideoGpu is null ? null : (ConsoleKey.D, "video GPU check", GpuCheck),
                sectionFor: SectionOf,
                canPick: c => c != Production);

            // Esc on the entry screen has nowhere to go back to; re-render
            if (choice is null)
            {
                shell.TakeEscape();
                continue;
            }

            switch (choice)
            {
                case SetUp:
                    return ScreenOutcome.Continue;

                case Update:
                    updateAlexandria!(shell);

                    // The new version's Builder goes on once this one has closed its window
                    if (shell.Context.Handover is not null) return ScreenOutcome.Abort;

                    break;

                case BackUp:
                    backUpDatabase!(shell);
                    break;

                case SetUpBackups:
                    setUpBackups!(shell);
                    break;

                case Restore:
                    restoreDatabase!(shell);
                    break;

                case Upgrade:
                    upgradeDatabase!(shell);
                    break;

                case GpuCheck:
                    checkVideoGpu!(shell);
                    break;

                case ChangeLook:
                    PickTheme(shell, saveTheme ?? UiPreferencesStore.Save);
                    break;

                case StopChecking:
                case StartChecking:
                    SwitchChecking(shell, updates!);
                    break;
            }
        }
    }

    private static IRenderable NewVersion(AvailableRelease? release)
    {
        if (release is null) return new Rows();

        var text = $"This Builder is {BuilderVersion.Current}. \"Update Alexandria\" gets the newer one for an existing installation.";

        if (release.Notes is { } notes) text += $"\nWhat is new: {notes}";

        return new Rows(Views.InfoPanel($"Alexandria {release.Label} is available", Markup.Escape(text)), Views.Blank());
    }

    private static void SwitchChecking(Shell shell, UpdateNotice updates)
    {
        if (updates.Switch(shell.Context.Cancellation.Token)) return;

        shell.SetMain(new Rows(
            Views.Banner(),
            Views.WarningPanel("Your choice counts until you close the Builder, but it could not be saved for the next time.")));
        Widgets.WaitForEnter(shell);
        shell.TakeEscape();
    }

    private static ChoiceSection SectionOf(string choice) => choice switch
    {
        SetUp or Production => NewInstall,
        ChangeLook or StopChecking or StartChecking => Installer,
        _ => Existing,
    };

    private static IRenderable Describe(string choice)
    {
        var text = choice switch
        {
            SetUp => "A guided local install: features, network address, HTTPS and your admin account. Nothing is installed until you confirm the final summary.",
            Update => "Moves an installation to the newest version, with a backup first. If anything fails before it is open again, the old version comes back by itself.",
            BackUp => "Saves a tested copy of the database right away. Uploaded files are not included.",
            SetUpBackups => "Full and incremental backups with every change in between, into a folder and optionally S3, and when they run.",
            Restore => "Brings back a regular backup, a moment in time or a saved copy, and keeps the current database.",
            Upgrade => "Moves the database to a newer Postgres after you update Alexandria's source.",
            StopChecking => "The Builder asks for the newest version when it starts, and sends nothing about this machine. Pick this to stop it.",
            StartChecking => "Asks for the newest version when the Builder starts, and says here when there is one.",
            _ => "Preview the color themes. T switches the look on any screen.",
        };

        return Views.Note(text);
    }

    private static void PickTheme(Shell shell, Func<string, bool> saveTheme)
    {
        var selected = Widgets.AskSingleSelect(
            shell,
            new Rows(Views.Banner(), Views.Heading("Choose a look", "Each look keeps the same layout; only the colors change.")),
            "Looks",
            Themes.All,
            t => t.DisplayName,
            initialIndex: Themes.IndexOf(Theme.Active),
            detailFor: Views.ThemeSample,
            sectionFor: look => look.Light ? LightLooks : DarkLooks);

        // Esc here means "never mind": keep the current look and go back
        if (selected is null)
        {
            shell.TakeEscape();
            return;
        }

        Theme.Use(selected);

        if (!saveTheme(selected.Id))
        {
            shell.SetMain(new Rows(
                Views.Banner(),
                Views.WarningPanel(
                    "Your look is applied for this session, but it could not be saved. " +
                    $"Next time you run the installer it will start as {Themes.Default.DisplayName} again, in its dark or light variant to suit the terminal.")));

            Widgets.WaitForEnter(shell);
            shell.TakeEscape();
        }
    }
}
