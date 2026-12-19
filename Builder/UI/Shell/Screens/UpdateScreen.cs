using Builder.Backups;
using Builder.Backups.Models;
using Builder.Backups.Services;
using Builder.Catalog;
using Builder.Common;
using Builder.Configuration;
using Builder.Credentials;
using Builder.Deployment;
using Builder.Docker;
using Builder.SystemCheck;
using Builder.UI.Shell.Input;
using Builder.UI.Shell.Screens.Components;
using Builder.UI.Shell.Sidebar;
using Builder.UI.Theming;
using Builder.Updates;
using Builder.Updates.Models;
using Builder.Updates.Services;
using Builder.Workflow;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens;

// Moves an existing installation to this Builder's release. Settings can be changed on the way,
// through the same screens a new installation uses.
public sealed class UpdateScreen(ISystemChecker checker, IBackupDocker databases, IDockerService docker, ICredentialService credentials,
    IResourceCalculator calculator, UpdateCheck check, AlexandriaUpdate update, ReleaseFolder? release,
    Func<InstalledVersion, IReadOnlyList<Func<Shell, ScreenOutcome>>> settingsScreens, Func<CancellationToken, AvailableRelease> findNewest,
    ReleaseDownload download)
{
    private const string Title = "Update Alexandria";
    private const string ChooseStep = "Installation";
    private const string SettingsStep = "Settings";
    private const string ReviewStep = "Review";
    private const string UpdateStep = "Update";

    private const string SameSettings = "Update with the same settings";
    private const string ChangeSettings = "Change settings first";
    private const string Start = "Update now";
    private const string Leave = "Go back";
    private const string Download = "Download it and continue";
    private const string Finish = "Finish the update";
    private const string PutBack = "Put the previous version back";
    private const string StartPrevious = "Start the previous version";

    private const int ShownNotes = 14;

    // Null for a Builder that runs from a checkout.
    private readonly Version? _current = release?.Number ?? ReleaseFolder.CurrentNumber;

    // Opened by `--update`, as the only screen. Leaving without updating is not a failure.
    public ScreenOutcome RunAlone(Shell shell) => Run(shell, shell.Context.Update?.SettingsFolder) ? ScreenOutcome.Continue : ScreenOutcome.Abort;

    // False when an update failed. The folder is asked for when none is given.
    public bool Run(Shell shell, string? folder = null)
    {
        using var task = shell.BeginTask(Title, [ChooseStep, ReviewStep, UpdateStep, DatabaseTaskPage.DoneStep]);
        var context = shell.Context;
        var before = (context.Config, context.AdminAccount, context.AdminUsernameCustomized, context.PublicHostDraft, context.FeaturesSelected);

        context.DeploymentLogPath = null;

        try
        {
            if (Choose(shell, task, folder) is not { } chosen) return true;

            var (target, database) = chosen;

            if (new UpdateFolder(target).Unfinished() is { } record)
            {
                if (NewerBuilder(target, record) is not { } builder) return Continue(shell, task, target, record);

                HandOver(context, builder, target);

                return true;
            }

            if (_current is null) throw new UpdateException(UpdateText.NoRelease);

            if (database is null) throw new UpdateException("The containers of this installation were not found in Docker. Start Alexandria first.");

            if (!database.Running) throw new UpdateException($"The database of {database.Project} is not running. Start Alexandria first.");

            var (newer, problem) = FindNewer(shell, target);

            if (newer is not null)
            {
                var choice = OfferDownload(shell, newer, InstalledVersion.Of(InstallationLoader.ReadSaved(target)));

                if (choice is null or Leave) return true;

                if (choice == Download)
                {
                    HandOver(context, Fetch(shell, newer, target), target);

                    return true;
                }
            }

            var own = release ?? throw new UpdateException(UpdateText.NoRelease);

            shell.SetMain(() => Working("Looking at the installation…"), [], animated: true);
            var plan = shell.RunResponsive(() => check.Run(target, own, database, context.Cancellation.Token));
            task.Fact("Version", $"{plan.Installed.Label} → {own.Label}");
            task.Step(ReviewStep);

            return Review(shell, task, target, plan, problem);
        }
        catch (Exception error) when (UpdateException.Explains(error))
        {
            // Only work that began has a log.
            var title = context.DeploymentLogPath is null ? "This cannot be updated now" : "The update did not finish";
            DatabaseTaskPage.Show(shell, Views.Heading(Title), Views.ErrorPanel(title, Markup.Escape(error.Message)), LogNote(context));

            return false;
        }
        finally
        {
            if (!context.Cancellation.IsCancellationRequested) context.CancelledMessage = null;

            // The wizard on the welcome screen starts with its own choices, and reads the folder again.
            (context.Config, context.AdminAccount, context.AdminUsernameCustomized, context.PublicHostDraft, context.FeaturesSelected) = before;
            context.InspectedTarget = null;
            context.ApprovedEnvironmentContent = null;
        }
    }

    // Null for both when this Builder already brings the newest version. The problem is why that is not
    // known, which does not stand in the way of an update to this Builder's own version.
    private (AvailableRelease? Newer, string? Problem) FindNewer(Shell shell, string target)
    {
        var installed = InstalledVersion.Of(InstallationLoader.ReadSaved(target));
        shell.SetMain(() => Working("Looking for the newest version…"), [], animated: true);
        AvailableRelease newest;

        try
        {
            newest = shell.RunResponsive(() => findNewest(shell.Context.Cancellation.Token));
        }
        catch (UpdateException error) when (BringsUpdate(installed))
        {
            return (null, error.Message);
        }

        if (installed.IsOlderThan(newest.Number) && (release is null || newest.Number > release.Number)) return (newest, null);

        if (!BringsUpdate(installed)) throw new UpdateException($"There is no newer version than Alexandria {installed.Display}, which is installed already.");

        return (null, null);
    }

    // Test builds share a number, so only the same label means the same version.
    private bool BringsUpdate(InstalledVersion installed) =>
        release is not null && installed.Label != release.Label && !(installed.Number > release.Number);

    private string? OfferDownload(Shell shell, AvailableRelease newer, InstalledVersion installed)
    {
        var useThis = $"Update to {_current} with this Builder";
        var reason = release is null
            ? "This Builder has lost its Source folder, so it cannot update on its own."
            : $"This Builder is {release.Label}.";
        var rows = new List<IRenderable>
        {
            Views.Heading(Title, $"Alexandria {newer.Label} is available. {reason}"),
            Views.Note("Its Builder is downloaded, checked and opened here. It shows what changes and asks before it starts."),
        };

        if (newer.Notes is { } notes) rows.Add(Views.Note($"What is new: {notes}"));

        rows.Add(Views.Blank());
        string[] options = BringsUpdate(installed) ? [Download, useThis, Leave] : [Download, Leave];
        var choice = Widgets.AskSingleSelect(shell, new Rows(rows), $"Get Alexandria {newer.Label}?", options, option => option);
        shell.TakeEscape();

        return choice;
    }

    // Returns the new Builder.
    private string Fetch(Shell shell, AvailableRelease newer, string target)
    {
        var context = shell.Context;
        var status = $"Downloading Alexandria {newer.Label}…";
        context.CancelledMessage = "The download was cancelled. " + UpdateText.NothingChanged;
        shell.SetMain(() => Working(Volatile.Read(ref status)), [], animated: true);
        var folder = shell.RunResponsive(() => download.Run(newer, target, text => Volatile.Write(ref status, text), context.Cancellation.Token));

        return Path.Combine(folder, ReleaseFolder.ExecutableName);
    }

    // A newer version's Builder began it, so only that one knows how to go on.
    private string? NewerBuilder(string target, UpdateRecord record)
    {
        if (_current is null || InstalledVersion.NumberOf(record.To) is not { } number || number <= _current) return null;

        var builder = Path.Combine(new UpdateFolder(target).ForVersion(record.To), ReleaseFolder.ExecutableName);

        return File.Exists(builder) ? builder : null;
    }

    private static void HandOver(InstallationContext context, string builder, string target) =>
        context.Handover = new BuilderHandover(builder, ["--update", "--settings", target]);

    // Without a database when the folder's containers are gone, which an update that was cut off does not need.
    private (string Folder, AlexandriaDatabase? Database)? Choose(Shell shell, ShellTask task, string? folder)
    {
        if (folder is null)
        {
            var chosen = DatabaseTaskPage.Choose(shell, task, Title,
                ["Moves an installation to the newest version.", "Nothing changes until you confirm it."], checker, databases,
                whenStopped: "Not running. Only an update that was cut off can be continued here.");

            if (chosen is null) return null;

            RequireInstallation(chosen.Folder);

            return (chosen.Folder, chosen);
        }

        RequireInstallation(folder);
        var project = InstallationLoader.ReadSaved(folder).ProjectName;
        task.Fact(DatabaseTaskPage.StackFact, project);
        shell.SetMain(() => Working("Looking for the installation…"), [], animated: true);
        var database = shell.RunResponsive(() =>
        {
            if (checker.GetDockerContextError() is { } contextError) throw new BackupException(contextError);

            return databases.FindDatabases(shell.Context.Cancellation.Token).FirstOrDefault(found => found.Project == project);
        });

        return (folder, database);
    }

    private static void RequireInstallation(string folder)
    {
        if (!File.Exists(Path.Combine(folder, "alexandria-config.json")) || !File.Exists(Path.Combine(folder, ".env")))
        {
            throw new UpdateException(UpdateText.NotABuilderInstallation);
        }
    }

    private bool Review(Shell shell, ShellTask task, string target, UpdatePlan plan, string? problem)
    {
        while (true)
        {
            var choice = Widgets.AskSingleSelect(shell, Offer(plan, problem), "How do you want to update?", [SameSettings, ChangeSettings, Leave],
                option => option, detailFor: option => option == ChangeSettings
                    ? Views.Note("Opens the features, network, certificate and audio model screens with your current choices. They take effect with the update.")
                    : null, aside: Changes(plan), detailBelow: true);
            shell.TakeEscape();

            if (choice is null or Leave) return true;

            // Read again each time, so choices from a round that was left are not carried along.
            Load(shell.Context, target, plan.Release);
            var screens = new List<Func<Shell, ScreenOutcome>> { s => SystemCheckScreen.Run(s, checker, calculator) };

            if (choice == ChangeSettings) screens.InsertRange(0, settingsScreens(plan.Installed));

            task.Steps([ChooseStep, SettingsStep, ReviewStep, UpdateStep, DatabaseTaskPage.DoneStep]);
            task.Step(SettingsStep);
            var settled = Walk(shell, screens) && Settle(shell, plan);
            task.Step(ReviewStep);

            if (settled && Confirm(shell, target, plan)) break;
        }

        task.Step(UpdateStep);
        var result = Work(shell, $"Updating to {plan.Release.Label}", UpdateStage.Copying, progress => update.Run(shell.Context, plan, progress));
        ShowResult(shell, task, result);

        return true;
    }

    private static void Load(InstallationContext context, string target, ReleaseFolder release)
    {
        context.Config = new InstallationConfig { Features = context.Features, InstallPath = target, SourceRoot = release.Source };

        // The network screen prefers it over the saved address, and it can be from another installation.
        context.PublicHostDraft = null;
        InstallationLoader.Load(context);
    }

    // Back on the first screen returns to the choice before it.
    private static bool Walk(Shell shell, IReadOnlyList<Func<Shell, ScreenOutcome>> screens)
    {
        var movingBack = false;

        for (var index = 0; index < screens.Count;)
        {
            shell.TakeEscape();
            var outcome = screens[index](shell);

            if (outcome == ScreenOutcome.Abort)
            {
                // The choices come back instead, and an update that succeeds from there is not a failure.
                shell.Context.ShouldAbort = false;

                return false;
            }

            if (outcome != ScreenOutcome.Skip) movingBack = outcome == ScreenOutcome.Back;

            index += movingBack ? -1 : 1;

            if (index < 0) return false;
        }

        shell.TakeEscape();

        return true;
    }

    private bool Settle(Shell shell, UpdatePlan plan)
    {
        var context = shell.Context;

        try
        {
            if (SourceAssetValidator.Validate(plan.Release.Source, context.Features) is { } sourceError) throw new UpdateException(sourceError);

            shell.SetMain(() => Working("Checking the settings…"), [], animated: true);
            shell.RunResponsive(() => InstallationLoader.Resolve(context, credentials, docker));
            context.Config.SourceVersion = plan.Release.Commit;

            return true;
        }
        catch (Exception error) when (UpdateException.Explains(error))
        {
            DatabaseTaskPage.Show(shell, Views.Heading(Title), Views.ErrorPanel("These settings cannot be used", Markup.Escape(error.Message)),
                Views.Note("Nothing was changed."));

            return false;
        }
    }

    private static bool Confirm(Shell shell, string target, UpdatePlan plan)
    {
        var context = shell.Context;
        var changes = SettingsChanges.Describe(InstallationLoader.ReadSaved(target), context.Config);
        var rows = new List<IRenderable>
        {
            Views.Heading("Ready to update", "Nothing was changed yet."),
            Views.Facts([
                ("Installation", context.Config.ProjectName),
                ("Version", $"{plan.Installed.Display} → {plan.Release.Label}"),
                ("Database", UpdateText.Databases(plan.Migrations)),
                ("Space on Docker's disk", $"up to {BackupText.Size(plan.NeededBytes)} needed, {BackupText.Size(plan.FreeBytes)} free"),
            ]),
            Views.Blank(),
            Views.Section("Settings that change"),
        };

        rows.Add(changes.Count == 0 ? Views.Note("None") : Views.Facts(changes));
        rows.Add(Views.Blank());
        var course = new Rows(Views.InfoPointsPanel("What happens",
        [
            "The database is backed up and the new version is built while Alexandria keeps running. That is the long part.",
            "Alexandria is then closed for a few minutes while it switches, longer when the database has much to change. Let uploads finish first.",
            "If anything fails before it is open again, the previous version comes back with its data from just before the switch.",
        ]));
        var choice = Widgets.AskSingleSelect(shell, new Rows(rows), "Ready?", [Start, Leave], option => option, aside: course);
        shell.TakeEscape();

        return choice == Start;
    }

    private bool Continue(Shell shell, ShellTask task, string target, UpdateRecord record)
    {
        task.Fact("Version", $"{record.From} → {record.To}");
        task.Step(ReviewStep);
        var opening = record.Phase == UpdatePhase.Opening;
        var action = record.Phase switch
        {
            UpdatePhase.Opening => Finish,
            UpdatePhase.Restored => StartPrevious,
            _ => PutBack,
        };
        IRenderable heading = Views.Heading(Title, UpdateText.Interrupted(record));

        if (action == PutBack && record.Kept)
        {
            heading = new Rows(heading, Views.AttentionPanel("Before you put it back", UpdateText.LostByGoingBack(record), severe: true), Views.Blank());
        }

        var choice = Widgets.AskSingleSelect(shell, heading, "What now?", [action, Leave], option => option);
        shell.TakeEscape();

        if (choice != action) return true;

        var context = shell.Context;
        context.Config = InstallationLoader.ReadSaved(target);
        task.Step(UpdateStep);

        if (opening)
        {
            ShowResult(shell, task, Work(shell, $"Finishing the update to {record.To}", UpdateStage.Opening,
                progress => update.Finish(context, record, progress)));

            return true;
        }

        Work(shell, $"Going back to {record.From}", UpdateStage.GoingBack, progress =>
        {
            update.GoBack(target, record, progress);

            return true;
        });
        task.Step(DatabaseTaskPage.DoneStep);
        DatabaseTaskPage.Show(shell, Views.Heading(Title), Views.SuccessPanel($"{record.From} runs again", "You can start the update again whenever you like."));

        return true;
    }

    private static T Work<T>(Shell shell, string heading, UpdateStage first, Func<UpdateProgress, T> work)
    {
        var context = shell.Context;
        var gate = new object();
        var current = first;
        UpdateStage? failed = null;
        var output = new WorkOutput();
        var redactor = new SecretRedactor(() => context.Config.EnvironmentValues);
        using var log = new DeploymentLog(context);

        var progress = new UpdateProgress
        {
            OnStage = stage =>
            {
                log.Write("stage", UpdateText.Describe(stage));

                lock (gate)
                {
                    if (stage == UpdateStage.GoingBack && first != stage) failed = current;

                    current = stage;
                    output.Clear();
                }
            },
            OnOutput = line =>
            {
                var safe = redactor.Redact(line);
                log.Write("output", safe);

                lock (gate) output.Add(safe);
            },
        };

        shell.SetMain(() =>
        {
            lock (gate) return Progress(heading, first, current, failed, output.View(Shell.HasTwoColumns), log.FilePath);
        }, [], animated: true);

        return shell.RunResponsive(() =>
        {
            // After Ctrl+C this page is gone, so the outcome has to be told on the way out.
            try
            {
                var result = work(progress);
                context.CancelledMessage = "The update was already finished when it was cancelled.";
                log.Write("session", "Finished.");

                return result;
            }
            catch (Exception error)
            {
                context.CancelledMessage = error.Message;
                log.Write("error", error.Message);

                throw;
            }
        });
    }

    private static IRenderable Progress(string heading, UpdateStage first, UpdateStage current, UpdateStage? failed, IRenderable? work, string logPath)
    {
        var stages = Enum.GetValues<UpdateStage>()
            .Where(stage => stage >= first && (stage != UpdateStage.GoingBack || current == UpdateStage.GoingBack)).ToArray();
        var width = stages.Max(stage => UpdateText.Describe(stage).Length);
        var checks = Views.CheckRows(stages.Select(stage => new CheckRow { Label = UpdateText.Describe(stage), State = State(stage, current, failed) }), width);
        var notes = new List<IRenderable>();

        if (current < UpdateStage.Opening) notes.Add(Views.Note("Ctrl+C stops the update and keeps or restores the previous version."));

        notes.Add(Views.Note("Log: " + logPath));

        return Views.Working(Views.Heading(heading), checks, work, [.. notes]);
    }

    private static CheckState State(UpdateStage stage, UpdateStage current, UpdateStage? failed)
    {
        if (stage == current) return CheckState.Running;

        if (failed is { } point)
        {
            if (stage == point) return CheckState.Failed;

            return stage < point ? CheckState.Passed : CheckState.Skipped;
        }

        return stage < current ? CheckState.Passed : CheckState.Pending;
    }

    private static void ShowResult(Shell shell, ShellTask task, UpdateResult result)
    {
        task.Step(DatabaseTaskPage.DoneStep);

        var facts = new List<(string Label, string Value)> { ("Address", shell.Context.Config.PublicEndpoint.Origin) };

        if (result.Backup is { } backup) facts.Add(("Backup from before", backup));

        facts.Add(("Kept of the old version", $"about {BackupText.Size(result.KeptBytes)}, until the next update"));

        var parts = new List<IRenderable>
        {
            Views.Heading(Title, shell.Context.Config.ProjectName),
            Views.SuccessPanel($"Alexandria {result.To} is running", "Open it at the address below."),
            Views.Facts(facts),
        };

        if (result.Warnings.Count > 0)
        {
            parts.Add(Views.Blank());
            parts.Add(Views.AttentionPanel("Keep in mind", result.Warnings, severe: false));
        }

        parts.Add(LogNote(shell.Context));
        DatabaseTaskPage.Show(shell, [.. parts]);
    }

    private static IRenderable Offer(UpdatePlan plan, string? problem)
    {
        var rows = new List<IRenderable>
        {
            Views.Heading(Title, $"From {plan.Installed.Display} to {plan.Release.Label}."),
        };

        if (problem is not null)
        {
            rows.Add(Views.WarningPanel($"There may be a newer version, which could not be checked. {problem}"));
            rows.Add(Views.Blank());
        }

        return new Rows(rows);
    }

    private static IRenderable Changes(UpdatePlan plan)
    {
        var rows = new List<IRenderable>();

        if (plan.Notes.Count > 0)
        {
            rows.Add(Views.Section("What is new"));
            rows.Add(new Text(string.Join("\n", plan.Notes.Take(ShownNotes))));

            if (plan.Notes.Count > ShownNotes)
            {
                rows.Add(Views.Note($"{plan.Notes.Count - ShownNotes} more lines in {Path.Combine(plan.Release.Source, ReleaseNotes.FileName)}"));
            }

            rows.Add(Views.Blank());
        }

        var features = FeatureCatalog.ToggleFeatures.Where(feature => IsNew(feature, plan.Installed)).Select(feature => feature.Label).ToArray();

        if (features.Length > 0)
        {
            rows.Add(Views.InfoPointsPanel("New features, off until you switch them on", features));
            rows.Add(Views.Blank());
        }

        return new Rows(rows);
    }

    // The versions from before the first release already had everything it came with.
    public static bool IsNew(InstallFeature feature, InstalledVersion installed)
    {
        var since = Version.Parse(feature.Since);

        return since > InstalledVersion.FirstRelease && installed.IsOlderThan(since);
    }

    private static IRenderable LogNote(InstallationContext context) =>
        context.DeploymentLogPath is { } path ? Views.Note("Log: " + path) : Views.Blank();

    private static IRenderable Working(string what) => new Rows(
        Views.Heading(Title),
        new Markup($"[bold {Theme.Active.Ac}]{Views.SpinnerFrame()}[/] {Markup.Escape(what)}"));
}
