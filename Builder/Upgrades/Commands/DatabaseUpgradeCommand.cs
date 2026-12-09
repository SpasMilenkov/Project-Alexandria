using Builder.Backups;
using Builder.Backups.Commands;
using Builder.Backups.Services;
using Builder.SystemCheck;
using Builder.Upgrades.Models;
using Builder.Upgrades.Services;

namespace Builder.Upgrades.Commands;

// `--upgrade database`: the upgrade without the wizard or any questions.
public sealed class DatabaseUpgradeCommand(ISystemChecker checker, IBackupDocker databases, DatabaseUpgrade upgrade)
{
    public int Run(UpgradeRequest request, TextWriter output, TextWriter errors, CancellationToken cancellationToken)
    {
        try
        {
            if (checker.GetDockerContextError() is { } contextError) throw new BackupException(contextError);

            var database = DatabaseBackupCommand.Choose(databases.FindDatabases(cancellationToken), request.Project);
            output.WriteLine($"Upgrading the database of {database.Project}. Alexandria is stopped while its data is moved.");

            var result = upgrade.Run(database, stage => output.WriteLine($"  {UpgradeText.Describe(stage)}..."), cancellationToken);

            output.WriteLine();
            output.WriteLine(UpgradeText.Summary(result));
            output.WriteLine("Backup from before the upgrade: " + result.BackupFolder);
            output.WriteLine(UpgradeText.OldVolume(result));

            return 0;
        }
        catch (Exception error) when (UpgradeException.Explains(error))
        {
            errors.WriteLine("The upgrade did not finish. " + error.Message);

            return 1;
        }
    }
}
