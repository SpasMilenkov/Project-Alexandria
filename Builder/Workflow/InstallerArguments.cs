using Builder.Backups;
using Builder.Backups.Models;
using Builder.Configuration;

namespace Builder.Workflow;

public static class InstallerArguments
{
    public const string Usage = "Usage: Builder [--settings <installation-settings-folder>]\n" +
                                "       Builder --diagnose gpu [--settings <installation-settings-folder>]\n" +
                                "       Builder --backup database [--project <name>] [--name <text>] [--to <folder>]\n" +
                                "Select an existing settings folder to review and repair the same installation.\n" +
                                "--diagnose gpu tests which GPUs the transcoding worker can encode video on,\n" +
                                "building a temporary worker image from source when none is installed.\n" +
                                "--backup database saves a tested copy of the database, without uploaded files. --project\n" +
                                "chooses between several installations and --name labels the backup.";

    public static bool Apply(string[] arguments, InstallationContext context)
    {
        if (arguments.Length == 0) return true;
        if (arguments is ["--help"] or ["-h"]) return false;

        if (arguments is ["--diagnose", "gpu", .. var options])
        {
            context.InstallPath = options switch
            {
                [] => DefaultSettingsFolder(context),
                ["--settings", var folder] => Resolve(folder, context),
                _ => throw new ArgumentException(Usage),
            };
            context.DiagnoseGpu = true;

            return true;
        }

        if (arguments is ["--backup", "database", .. var backupOptions])
        {
            context.Backup = ParseBackup(backupOptions, context);

            return true;
        }

        if (arguments is not ["--settings", var path])
        {
            throw new ArgumentException(Usage);
        }

        context.InstallPath = Resolve(path, context);
        var inspection = InstallationConfigurationResolver.Inspect(context);

        if (inspection.SavedConfiguration is { } saved)
        {
            context.SourceRoot = saved.SourceRoot;
        }

        return true;
    }

    private static BackupRequest ParseBackup(string[] options, InstallationContext context)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        for (var index = 0; index < options.Length; index += 2)
        {
            if (options[index] is not ("--project" or "--name" or "--to") || index + 1 == options.Length ||
                !values.TryAdd(options[index], options[index + 1]))
            {
                throw new ArgumentException(Usage);
            }
        }

        var name = values.GetValueOrDefault("--name");

        if (BackupName.Validate(name) is { } error) throw new ArgumentException(error);

        return new BackupRequest
        {
            Project = values.GetValueOrDefault("--project"),
            Name = name,
            Folder = values.TryGetValue("--to", out var folder) ? Resolve(folder, context) : null,
        };
    }

    // The launch folder when it holds an installation, otherwise the checkout setup runs from,
    // which is where an installation lives unless another folder was chosen.
    public static string DefaultSettingsFolder(InstallationContext context)
    {
        if (File.Exists(Path.Combine(context.LaunchDirectory, "alexandria-config.json"))) return context.LaunchDirectory;

        return PathResolver.FindSourceRoot(context.LaunchDirectory) ?? context.LaunchDirectory;
    }

    private static string Resolve(string path, InstallationContext context)
    {
        if (!PathResolver.TryResolve(path, context.LaunchDirectory, out var target, out var error))
        {
            throw new ArgumentException(error);
        }

        return target;
    }
}
