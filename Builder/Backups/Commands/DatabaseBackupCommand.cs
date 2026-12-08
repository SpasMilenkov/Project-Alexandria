using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.Services;
using Builder.SystemCheck;

namespace Builder.Backups.Commands;

// `--backup database`: one backup without the wizard or any questions, so a schedule can run it.
public sealed class DatabaseBackupCommand(ISystemChecker checker, IBackupDocker docker, BackupFolders folders, TimeProvider time)
{
    public int Run(BackupRequest request, TextWriter output, TextWriter errors, CancellationToken cancellationToken)
    {
        try
        {
            if (checker.GetDockerContextError() is { } contextError) throw new BackupException(contextError);

            var database = Choose(docker.FindDatabases(cancellationToken), request.Project);
            output.WriteLine($"Backing up the database of {database.Project}. Alexandria can stay in use.");

            var result = new DatabaseBackup(docker, folders, time).Run(database, request.Name, request.Folder ?? folders.Default,
                stage => output.WriteLine($"  {BackupText.Describe(stage)}..."), cancellationToken);

            output.WriteLine();
            output.WriteLine("Backup saved and tested: " + result.Folder);
            output.WriteLine(BackupText.Contents(result));
            output.WriteLine(BackupText.FilesNotIncluded);

            foreach (var warning in result.Warnings)
            {
                output.WriteLine("Warning: " + warning);
            }

            return 0;
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            errors.WriteLine("No backup was made. " + error.Message);

            return 1;
        }
    }

    internal static AlexandriaDatabase Choose(IReadOnlyList<AlexandriaDatabase> databases, string? project)
    {
        if (databases.Count == 0) throw new BackupException("No Alexandria database was found in Docker.");

        var known = string.Join(", ", databases.Select(BackupText.Describe));
        var matching = databases.Where(database => project is null || database.Project == project).ToArray();

        return matching.Length switch
        {
            0 => throw new BackupException($"There is no Alexandria project named {project}. Found: {known}."),
            1 => matching[0],
            _ => throw new BackupException($"There is more than one Alexandria database. Choose one with --project. Found: {known}."),
        };
    }
}
