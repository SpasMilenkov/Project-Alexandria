using Builder.Backups;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Restores.Models;
using Builder.Updates.Services;

namespace Builder.Restores.Services;

// Brings back a lost machine's database from its S3 bucket and the passphrase alone, into a stack
// without backups, and continues the backups of that machine from then on.
public sealed class BackupRecovery(IPgBackRestDocker docker, BackupSetup setup, DatabaseRestore restore, TimeProvider time)
{
    // Connects to the bucket and finds the stacks whose backups it can read. Removes the configuration
    // again when none can be read. Call Abandon when the user stops here. Until Recover, the stack does
    // not count as set up, so one left behind by a closed terminal does not block a new attempt.
    public RecoveryConnection Connect(BackupStack stack, BackupSetupRequest request, CancellationToken cancellationToken)
    {
        RequireBucket(request);
        UpdateFolder.RequireSettled(stack.WorkingDirectory);
        string? container = null;
        var added = false;

        try
        {
            (_, added) = setup.PrepareFolder(stack, request.Folder, cancellationToken);
            container = docker.StartBackupContainer(stack, cancellationToken);
            Configure(stack, request, PgBackRestConfig.Stanza(stack.Project), container, markSetUp: false, cancellationToken);
            var stanzas = PgBackRestInfo.Stanzas(docker.Info(container, null, cancellationToken), BackupRepository.Bucket);

            if (stanzas.Count == 0)
            {
                throw new RestoreException("No backups in this bucket could be read. Check the bucket's details and the passphrase.");
            }

            return new RecoveryConnection { Stanzas = stanzas, AddedRepository = added };
        }
        catch (Exception error)
        {
            Abandon(stack, added, container, error);

            throw;
        }
    }

    public RestoreResult Recover(AlexandriaDatabase database, BackupStack stack, BackupSetupRequest request, RecoveryConnection connection,
        string stanza, Action<RestoreStage>? onStage, CancellationToken cancellationToken)
    {
        RequireBucket(request);
        var container = docker.FindBackupContainer(stack, cancellationToken);

        try
        {
            container ??= docker.StartBackupContainer(stack, cancellationToken);
            var certificates = Configure(stack, request, stanza, container, markSetUp: true, cancellationToken);

            // The database gets its client configuration now, so recovery can fetch WAL. Archiving
            // comes back with the restored data, which holds the lost machine's settings.
            var databaseContainer = docker.RecreateDatabase(stack, cancellationToken);
            setup.WriteClient(stack, Settings(request, stanza), certificates, cancellationToken);

            return restore.Run(database with { ContainerId = databaseContainer },
                new RestorePoint { Kind = RestorePointKind.Latest, Repository = BackupRepository.Bucket }, onStage, cancellationToken);
        }
        catch (Exception error) when (error is not RestoreException { Restored: true })
        {
            Abandon(stack, connection.AddedRepository, container, error);

            throw;
        }
    }

    public void Abandon(BackupStack stack, RecoveryConnection connection) => Abandon(stack, connection.AddedRepository, null);

    // After a failure the cause is what the user needs to see, so a problem here is only added to it.
    private void Abandon(BackupStack stack, bool addedRepository, string? container, Exception? cause = null)
    {
        try
        {
            setup.RemoveConfiguration(stack, container ?? docker.FindBackupContainer(stack, CancellationToken.None), addedRepository);
        }
        catch (Exception error) when (BackupException.Explains(error) || error is IOException)
        {
            var reason = cause is null ? string.Empty : cause.Message + " ";

            throw new RestoreException($"{reason}The backup configuration could not be removed again: {error.Message}");
        }
    }

    private BackupCertificates Configure(BackupStack stack, BackupSetupRequest request, string stanza, string container, bool markSetUp,
        CancellationToken cancellationToken)
    {
        var certificates = BackupCertificateFactory.Create(time);

        setup.WriteServer(stack, request, Settings(request, stanza), certificates, markSetUp, cancellationToken);
        docker.RestartBackupContainer(container, cancellationToken);

        return certificates;
    }

    private BackupSettings Settings(BackupSetupRequest request, string stanza) => new()
    {
        Stanza = stanza,
        LocalEncrypted = request.EncryptLocal,
        S3 = true,
        SetUpAt = time.GetUtcNow(),
    };

    private static void RequireBucket(BackupSetupRequest request)
    {
        if (request.S3 is null || string.IsNullOrEmpty(request.Passphrase))
        {
            throw new ArgumentException("A recovery needs the bucket and its passphrase.", nameof(request));
        }
    }
}
