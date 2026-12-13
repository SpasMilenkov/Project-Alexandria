using System.Diagnostics;
using System.Text.Json;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;

namespace Builder.Backups.PgBackRest.Services;

// Sets up regular backups for one stack. Until the first backups are saved, any failure, Ctrl+C or
// closed terminal turns archiving off again and removes the configuration, so a stack is either set
// up and backed up or left as it was.
public sealed class BackupSetup(IPgBackRestDocker docker, BackupFolders folders, TimeProvider time)
{
    public const string FolderName = "alexandria-pgbackrest";
    public const string RepositoryVariable = "PGBACKREST_REPOSITORY";

    // Fails for a stopped database, a Compose file without a backup container, or backups that are
    // already set up. Changes nothing.
    public BackupStack Inspect(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        if (!database.Running) throw new BackupException($"The database of {database.Project} is not running. Start it first.");

        var stack = docker.ReadStack(database, cancellationToken);

        if (docker.ReadSettings(stack, cancellationToken) is not null)
        {
            throw new BackupException($"Regular backups are already set up for {database.Project}.");
        }

        return stack;
    }

    // Works on a stopped database too, since only the backup container's settings are read.
    public bool IsSetUp(AlexandriaDatabase database, CancellationToken cancellationToken) =>
        docker.ReadSettings(docker.ReadStack(database, cancellationToken), cancellationToken) is not null;

    // Stacks that share an env file share the backup folder, and moving it would strand the other
    // stack's backups, so a folder chosen before is used again.
    public static string? SharedFolder(BackupStack stack) => EnvironmentFile.Read(stack.EnvironmentFile, RepositoryVariable);

    public BackupSetupResult Run(BackupStack stack, BackupSetupRequest request, Action<BackupSetupStage>? onStage, CancellationToken cancellationToken)
    {
        if (request.NeedsPassphrase && string.IsNullOrEmpty(request.Passphrase))
        {
            throw new BackupException("Encrypted backups need a passphrase.");
        }

        var stanza = PgBackRestConfig.Stanza(stack.Project);
        var progress = new SetupProgress { Database = stack.DatabaseContainer };

        try
        {
            Report(onStage, BackupSetupStage.Preparing);
            var (folder, added) = PrepareFolder(stack, request.Folder, cancellationToken);
            progress.AddedRepository = added;
            var backups = Configure(stack, request, stanza, progress, onStage, cancellationToken);

            return new BackupSetupResult
            {
                Stanza = stanza,
                Folder = folder,
                FirstBackups = backups,
                Warnings = Warnings(stack, request, folder),
            };
        }
        catch (Exception error)
        {
            GoBack(stack, stanza, progress, error);

            if (error is OperationCanceledException || BackupException.Explains(error)) throw;

            throw new BackupException($"Something unexpected went wrong, so backups were turned off again. {error.Message}");
        }
    }

    private RepositoryBackup[] Configure(BackupStack stack, BackupSetupRequest request, string stanza, SetupProgress progress,
        Action<BackupSetupStage>? onStage, CancellationToken cancellationToken)
    {
        Report(onStage, BackupSetupStage.Configuring);
        progress.BackupContainer = docker.StartBackupContainer(stack, cancellationToken);
        var certificates = BackupCertificateFactory.Create(time);
        var settings = new BackupSettings { Stanza = stanza, LocalEncrypted = request.EncryptLocal, S3 = request.S3 is not null, SetUpAt = time.GetUtcNow() };

        progress.Configured = true;
        WriteServer(stack, request, settings, certificates, markSetUp: true, cancellationToken);
        docker.RestartBackupContainer(progress.BackupContainer, cancellationToken);

        Report(onStage, BackupSetupStage.Restarting);
        progress.Database = docker.RecreateDatabase(stack, cancellationToken);
        WriteClient(stack, settings, certificates, cancellationToken);
        progress.Archiving = true;
        docker.SetArchiving(progress.Database, stanza, cancellationToken);

        // The restart archiving needs is also when a database made with large change files can
        // switch, before any backup depends on their size.
        if (docker.ReadChangeFileMegabytes(progress.Database, cancellationToken) > PgBackRestConfig.ChangeFileMegabytes)
        {
            docker.ShrinkChangeFiles(stack, progress.Database, cancellationToken);
        }
        else
        {
            docker.RestartDatabase(progress.Database, cancellationToken);
        }

        Report(onStage, BackupSetupStage.Checking);
        progress.CreatedStanza = docker.CreateStanza(progress.BackupContainer, stanza, cancellationToken);
        docker.Check(progress.BackupContainer, stanza, cancellationToken);

        Report(onStage, BackupSetupStage.BackingUp);
        var migration = docker.ReadMigration(progress.Database, cancellationToken);

        foreach (var repository in RegularBackup.Repositories(settings))
        {
            docker.Backup(progress.BackupContainer, stanza, BackupKind.Full, repository, migration, cancellationToken);
        }

        var saved = PgBackRestInfo.Backups(docker.Info(progress.BackupContainer, stanza, cancellationToken), stanza);
        cancellationToken.ThrowIfCancellationRequested();

        return saved.GroupBy(backup => backup.Repository).Select(group => group.Last()).ToArray();
    }

    // Without the settings file the stack does not count as set up, which suits a configuration that
    // is only there to look into a bucket.
    internal void WriteServer(BackupStack stack, BackupSetupRequest request, BackupSettings settings, BackupCertificates certificates,
        bool markSetUp, CancellationToken cancellationToken)
    {
        var files = new Dictionary<string, string>
        {
            [PgBackRestConfig.ConfigFile] = PgBackRestConfig.Server(settings.Stanza, request, stack.DataPath, stack.DatabaseUser),
            ["ca.crt"] = certificates.Authority,
            ["server.crt"] = certificates.ServerCertificate,
            ["server.key"] = certificates.ServerKey,
        };

        if (markSetUp) files[PgBackRestConfig.SettingsFile] = JsonSerializer.Serialize(settings, PgBackRestJsonContext.Default.BackupSettings);

        docker.WriteFiles(stack, stack.ServerVolume, files, cancellationToken);
    }

    internal void WriteClient(BackupStack stack, BackupSettings settings, BackupCertificates certificates, CancellationToken cancellationToken) =>
        docker.WriteFiles(stack, stack.ClientVolume, new Dictionary<string, string>
        {
            [PgBackRestConfig.ConfigFile] = PgBackRestConfig.Client(settings.Stanza, settings.S3, stack.DataPath),
            ["ca.crt"] = certificates.Authority,
            ["client.crt"] = certificates.ClientCertificate,
            ["client.key"] = certificates.ClientKey,
        }, cancellationToken);

    // Leaves the stack as it was before any configuration, with the backup container idle. The folder
    // is forgotten only when this setup chose it.
    internal void RemoveConfiguration(BackupStack stack, string? backupContainer, bool addedRepository)
    {
        docker.RemoveFiles(stack, stack.ClientVolume, CancellationToken.None);
        docker.RemoveFiles(stack, stack.ServerVolume, CancellationToken.None);

        if (backupContainer is not null) docker.RestartBackupContainer(backupContainer, CancellationToken.None);

        if (addedRepository) EnvironmentFile.Remove(stack.EnvironmentFile, RepositoryVariable);
    }

    // Added is true when the env file did not name a folder yet, so going back has to remove it again.
    internal (string Folder, bool Added) PrepareFolder(BackupStack stack, string chosen, CancellationToken cancellationToken)
    {
        var shared = SharedFolder(stack);
        var folder = shared ?? Path.Combine(chosen, FolderName);

        if (shared is null && folders.Validate(chosen) is { } problem) throw new BackupException(problem);

        Directory.CreateDirectory(folder);

        docker.PrepareRepository(stack, folder, cancellationToken);

        if (shared is null) EnvironmentFile.Set(stack.EnvironmentFile, RepositoryVariable, folder);

        return (folder, shared is null);
    }

    // Every step is tried even when one fails, so one problem does not leave the rest half set up.
    // Archiving goes first, so nothing is sent to backups that are about to disappear.
    private void GoBack(BackupStack stack, string stanza, SetupProgress progress, Exception cause)
    {
        var steps = new List<Action>();

        if (progress.Archiving)
        {
            steps.Add(() => docker.SetArchiving(progress.Database, null, CancellationToken.None));
            steps.Add(() => docker.RestartDatabase(progress.Database, CancellationToken.None));
        }

        // Only what this setup created, never backups that were already there.
        if (progress.CreatedStanza && progress.BackupContainer is { } container)
        {
            steps.Add(() => docker.DeleteStanza(container, stanza, CancellationToken.None));
        }

        if (progress.Configured)
        {
            steps.Add(() => docker.RemoveFiles(stack, stack.ClientVolume, CancellationToken.None));
            steps.Add(() => docker.RemoveFiles(stack, stack.ServerVolume, CancellationToken.None));
        }

        if (progress.BackupContainer is { } idle) steps.Add(() => docker.RestartBackupContainer(idle, CancellationToken.None));

        if (progress.AddedRepository) steps.Add(() => EnvironmentFile.Remove(stack.EnvironmentFile, RepositoryVariable));

        var problems = new List<string>();

        foreach (var step in steps)
        {
            try
            {
                step();
            }
            catch (Exception error)
            {
                problems.Add(error.Message);
            }
        }

        if (problems.Count == 0) return;

        var reason = cause is OperationCanceledException ? "The setup was cancelled." : cause.Message;

        throw new BackupException($"{reason} Turning backups off again did not fully work: {string.Join(" ", problems)}");
    }

    private static List<string> Warnings(BackupStack stack, BackupSetupRequest request, string folder)
    {
        var warnings = new List<string>();

        if (request.S3 is null && stack.DataFolder is not null && BackupFolders.ShareDisk(stack.DataFolder, folder))
        {
            warnings.Add("The backups are on the same disk as the database and there is no S3 copy, so both are lost if that disk fails.");
        }

        return warnings;
    }

    // A dropped connection takes the terminal with it, and that must not end the setup halfway.
    private static void Report(Action<BackupSetupStage>? onStage, BackupSetupStage stage)
    {
        try
        {
            onStage?.Invoke(stage);
        }
        catch (IOException error)
        {
            Trace.TraceWarning($"The setup stage {stage} could not be shown: {error.Message}");
        }
    }
}
