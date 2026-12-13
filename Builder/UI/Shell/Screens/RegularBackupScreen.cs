using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Schedule;
using Builder.Backups.Services;
using Builder.Backups.Status;
using Builder.Restores;
using Builder.Restores.Models;
using Builder.Restores.Services;
using Builder.SystemCheck;
using Builder.UI.Shell.Input;
using Builder.UI.Shell.Screens.Components;
using Builder.UI.Theming;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens;

// Sets up regular backups for a stack, or continues a lost machine's backups from its S3 bucket.
public static class RegularBackupScreen
{
    private const string Title = "Set up regular backups";
    private const string StartNew = "Start new backups";
    private const string Recover = "Recover a lost machine from its S3 bucket";
    private const string FolderOnly = "Only the backup folder";
    private const string WithBucket = "The backup folder and an S3 bucket";
    private const string EncryptFolder = "Encrypt the backup folder too";
    private const string PlainFolder = "Leave the backup folder unencrypted";
    private const string Proceed = "Go ahead";
    private const string Leave = "Go back";
    private const string SwitchNow = "Switch now";
    private const string SwitchLater = "Not now";

    public static void Run(Shell shell, ISystemChecker checker, IBackupDocker docker, BackupFolders folders, BackupSetup setup, BackupRecovery recovery,
        BackupSchedule schedule, BackupStatusReporter reporter, ChangeFileSwitch changeFiles)
    {
        try
        {
            string[] notes = ["Backs the database up into a folder, and optionally an S3 bucket, with every change in between."];

            if (DatabaseTaskPage.Choose(shell, Title, notes, checker, docker) is not { } database) return;

            var token = shell.Context.Cancellation.Token;

            // A stack set up before has nothing left to set up here but when its backups run.
            if (shell.RunResponsive(() => setup.IsSetUp(database, token)))
            {
                OfferSmallerChangeFiles(shell, changeFiles, database);
                BackupScheduleScreen.Run(shell, schedule, reporter, database);

                return;
            }

            var stack = shell.RunResponsive(() => setup.Inspect(database, token));
            var mode = BackupInputs.Choose(shell, Views.Heading(Title, database.Project), "What would you like to do?", [StartNew, Recover], Describe);
            var finished = false;

            if (mode == StartNew) finished = SetUp(shell, folders, setup, database, stack);

            if (mode == Recover) finished = RecoverMachine(shell, folders, recovery, database, stack);

            if (finished) BackupScheduleScreen.Run(shell, schedule, reporter, database);
        }
        catch (Exception error) when (RestoreException.Explains(error))
        {
            DatabaseTaskPage.Show(shell, Views.Heading(Title), Views.ErrorPanel("Nothing was set up", Markup.Escape(error.Message)));
        }
        finally
        {
            if (!shell.Context.Cancellation.IsCancellationRequested) shell.Context.CancelledMessage = null;
        }
    }

    private static string Describe(string mode) => mode == StartNew
        ? "For a stack that has never been backed up this way, or whose old backups you no longer need."
        : "For a new machine: restores the newest backup from the bucket and continues those backups. Needs the passphrase.";

    // True once backups are set up.
    private static bool SetUp(Shell shell, BackupFolders folders, BackupSetup setup, AlexandriaDatabase database, BackupStack stack)
    {
        var heading = Views.Heading(Title, database.Project);

        if (AskFolder(shell, folders, stack) is not { } folder) return false;

        var where = BackupInputs.Choose(shell, heading, "Where should backups go?", [FolderOnly, WithBucket], option => option == FolderOnly
            ? "Fine against mistakes and a broken database. A dead disk or a stolen machine takes the backups too."
            : "A second copy away from this machine, always encrypted.");

        if (where is null) return false;

        S3Repository? bucket = null;

        if (where == WithBucket && (bucket = BackupInputs.Bucket(shell, Title)) is null) return false;

        var encryption = BackupInputs.Choose(shell, heading, "Encrypt the backup folder?", [EncryptFolder, PlainFolder], option => option == EncryptFolder
            ? "Anyone who gets the folder, such as a lost external drive, can read nothing without the passphrase."
            : "Anyone who can read the folder can read the database. Fine on a disk only you can reach.");

        if (encryption is null) return false;

        var request = new BackupSetupRequest { Folder = folder, EncryptLocal = encryption == EncryptFolder, S3 = bucket };

        if (request.NeedsPassphrase)
        {
            if (AgreePassphrase(shell) is not { } passphrase) return false;

            request = request with { Passphrase = passphrase };
        }

        if (!Confirm(shell, database, "The database restarts once to turn on archiving, which takes a few seconds. Let uploads finish first.")) return false;

        var context = shell.Context;
        context.CancelledMessage = "Setup cancelled. Archiving is off again and nothing was kept.";

        var result = DatabaseTaskPage.RunStages<BackupSetupStage, BackupSetupResult>(shell, heading, PgBackRestText.Describe,
            onStage => setup.Run(stack, request, onStage, context.Cancellation.Token));
        var parts = new List<IRenderable>
        {
            heading,
            Views.SuccessPanel("Regular backups are set up", Markup.Escape(string.Join("\n", result.FirstBackups.Select(PgBackRestText.Describe)))),
            Views.Facts([("Folder", result.Folder), ("Name in the backups", result.Stanza)]),
            Views.Blank(),
            Views.InfoPointsPanel("Good to know",
            [
                "Every change now reaches the backups within an hour, and right away when the database is busy.",
                "Next, choose when full and incremental backups run by themselves.",
                BackupText.FilesNotIncluded,
            ]),
        };

        if (result.Warnings.Count > 0) parts.Add(Views.AttentionPanel("Keep in mind", result.Warnings, severe: false));

        DatabaseTaskPage.Show(shell, [.. parts]);

        return true;
    }

    // True once the lost machine's backups continue here.
    private static bool RecoverMachine(Shell shell, BackupFolders folders, BackupRecovery recovery, AlexandriaDatabase database, BackupStack stack)
    {
        var heading = Views.Heading(Title, database.Project);

        if (AskFolder(shell, folders, stack) is not { } folder) return false;
        if (BackupInputs.Bucket(shell, Title) is not { } bucket) return false;

        var passphrase = BackupInputs.Text(shell, Title, ["The passphrase you saved when the lost machine's backups were set up."],
            "Passphrase", null, BackupPassphrase.Validate, secret: true);

        if (passphrase is null) return false;

        var encryption = BackupInputs.Choose(shell, heading, "Encrypt the new backup folder?", [EncryptFolder, PlainFolder]);

        if (encryption is null) return false;

        var request = new BackupSetupRequest { Folder = folder, EncryptLocal = encryption == EncryptFolder, S3 = bucket, Passphrase = passphrase };
        var token = shell.Context.Cancellation.Token;
        var connection = shell.RunResponsive(() => recovery.Connect(stack, request, token));
        string? stanza;
        bool confirmed;

        try
        {
            stanza = connection.Stanzas.Count == 1
                ? connection.Stanzas[0]
                : BackupInputs.Choose(shell, heading, "Whose backups?", connection.Stanzas);
            confirmed = stanza is not null && Confirm(shell, database,
                $"The database of {database.Project} is replaced by the newest backup of {stanza}. Its current contents are kept in a volume of their own.");
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C at these questions would otherwise keep the bucket's configuration and the folder.
            try
            {
                recovery.Abandon(stack, connection);
            }
            catch (RestoreException error)
            {
                shell.Context.CancelledMessage = error.Message;
            }

            throw;
        }

        if (stanza is null || !confirmed)
        {
            shell.RunResponsive(() =>
            {
                recovery.Abandon(stack, connection);

                return true;
            });

            return false;
        }

        shell.Context.CancelledMessage = "Recovery cancelled. The previous database is running again.";

        var result = DatabaseTaskPage.RunStages<RestoreStage, RestoreResult>(shell, heading, RestoreText.Describe,
            onStage => recovery.Recover(database, stack, request, connection, stanza, onStage, token));

        DatabaseRestoreScreen.ShowResult(shell, heading, result);

        return true;
    }

    // Databases made before the switch keep their large change files until someone agrees to the
    // short stop here, so it is offered every time until then.
    private static void OfferSmallerChangeFiles(Shell shell, ChangeFileSwitch changeFiles, AlexandriaDatabase database)
    {
        var token = shell.Context.Cancellation.Token;

        if (!shell.RunResponsive(() => changeFiles.IsNeeded(database, token))) return;

        var heading = Views.Heading(Title, database.Project,
            "This database still writes its changes in 16 MB files, and each one the hourly send closes early is written in full. " +
            "Smaller files cut that to a fraction.");
        var choice = BackupInputs.Choose(shell, heading, "Switch to smaller change files?", [SwitchNow, SwitchLater], option => option == SwitchNow
            ? "The database stops for a few seconds, then a full backup is taken. Earlier backups stay and restore up to the switch."
            : "Keeps the large files for now. You are asked again next time.");

        if (choice != SwitchNow) return;

        shell.SetMain(() => new Rows(
            heading,
            new Markup($"[bold {Theme.Active.Ac}]{Views.SpinnerFrame()}[/] Switching and taking a full backup…")), [], animated: true);

        try
        {
            var result = shell.RunResponsive(() => changeFiles.Run(database, token));
            var parts = new List<IRenderable>
            {
                Views.Heading(Title, database.Project),
                Views.SuccessPanel("The database writes smaller change files", Markup.Escape(string.Join("\n", result.Backups.Select(PgBackRestText.Describe)))),
            };

            if (result.Warnings.Count > 0) parts.Add(Views.AttentionPanel("Keep in mind", result.Warnings, severe: false));

            DatabaseTaskPage.Show(shell, [.. parts]);
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            DatabaseTaskPage.Show(shell, Views.Heading(Title, database.Project), Views.ErrorPanel("The switch did not finish", Markup.Escape(error.Message)));
        }
    }

    // A second stack on the same env file keeps the folder of the first.
    private static string? AskFolder(Shell shell, BackupFolders folders, BackupStack stack)
    {
        if (BackupSetup.SharedFolder(stack) is { } shared)
        {
            var choice = BackupInputs.Choose(shell, Views.Heading(Title, $"Backups go into {shared}, the folder this stack's env file already names."),
                "Continue?", [Proceed, Leave]);

            return choice == Proceed ? Path.GetDirectoryName(shared) : null;
        }

        return BackupInputs.Folder(shell,
            Views.Heading(Title, $"A folder named {BackupSetup.FolderName} is made in here. A different disk than the database's is safest."),
            "Keep backups in", folders.Default, folders.Validate);
    }

    // Shown once and typed back in full, so nothing is encrypted with a passphrase nobody kept.
    private static string? AgreePassphrase(Shell shell)
    {
        var passphrase = BackupPassphrase.Generate();
        var copied = false;

        // Cleared only once it has been typed back, so a paste there still works, and history
        // tools keep less of it.
        try
        {
            if (!ShowPassphrase(shell, passphrase, () => copied = true)) return null;

            var typed = BackupInputs.Text(shell, Title, ["Type or paste the passphrase you saved, exactly as shown: lowercase, with the dashes."],
                "Passphrase", null, value => TypedBack(passphrase, value), secret: true);

            return typed is null ? null : passphrase;
        }
        finally
        {
            if (copied) TerminalClipboard.Clear();
        }
    }

    private static string? TypedBack(string passphrase, string typed)
    {
        if (typed.Length == 0) return "Nothing was entered. If you pasted, the clipboard was empty.";

        return BackupPassphrase.Matches(passphrase, typed) ? null : "This does not match. Press Ctrl+R to see it, then check each group, its case and the dashes.";
    }

    // False when the user goes back.
    private static bool ShowPassphrase(Shell shell, string passphrase, Action onCopy)
    {
        var copied = false;

        while (true)
        {
            IRenderable copyNote = copied
                ? Views.Note("Copied, if your terminal allows it. If pasting gives nothing, select the passphrase with the mouse instead.")
                : Views.Blank();

            shell.SetMain(new Rows(
                    Views.Heading(Title, "This passphrase encrypts the backups."),
                    Views.Highlight(passphrase),
                    copyNote,
                    Views.Blank(),
                    Views.WarningPanel(PgBackRestText.PassphraseWarning)),
                [new KeyHint("C", "copy"), new KeyHint("Enter", "I saved it"), new KeyHint("Esc", "back")]);

            var key = shell.Keys.Wait();

            if (shell.HandleGlobalKey(key)) continue;

            switch (key.Key)
            {
                case ConsoleKey.C:
                    TerminalClipboard.Copy(passphrase);
                    copied = true;
                    onCopy();

                    break;
                case ConsoleKey.Enter:
                    return true;
                case ConsoleKey.Escape:
                    return false;
            }
        }
    }

    private static bool Confirm(Shell shell, AlexandriaDatabase database, string note) =>
        BackupInputs.Choose(shell, Views.Heading(Title, database.Project, note), "Ready?", [Proceed, Leave]) == Proceed;
}
