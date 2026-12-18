using Builder.Backups;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Configuration;
using Builder.Updates.Models;
using Builder.Upgrades.Models;

namespace Builder.Workflow;

public static class InstallerArguments
{
    public const string Usage = "Usage: Builder [--settings <installation-settings-folder>]\n" +
                                "       Builder --diagnose gpu [--settings <installation-settings-folder>]\n" +
                                "       Builder --backup database [--project <name>] [--name <text>] [--to <folder>]\n" +
                                "       Builder --backup database --type full|incremental|auto|test [--project <name>]\n" +
                                "       Builder --upgrade database [--project <name>]\n" +
                                "       Builder --update [--settings <installation-settings-folder>]\n" +
                                "       Builder --version\n" +
                                "Select an existing settings folder to review and repair the same installation.\n" +
                                "--diagnose gpu tests which GPUs the transcoding worker can encode video on,\n" +
                                "building a temporary worker image from source when none is installed.\n" +
                                "--backup database saves a tested copy of the database, without uploaded files. --project\n" +
                                "chooses between several installations and --name labels the backup. With --type it makes a\n" +
                                "regular backup instead, into every repository set up on the welcome screen; auto takes a full\n" +
                                "one when the last full one is a week old and an incremental one otherwise, as the schedule does,\n" +
                                "which also runs a test restore every two weeks. test restores every repository's newest backup\n" +
                                "with all later changes into a throwaway database and checks it, changing nothing.\n" +
                                "--upgrade database moves the database to the Postgres version of the updated source, after a\n" +
                                "backup. Alexandria is stopped meanwhile.\n" +
                                "--update opens the update of an existing installation to the newest release, which is downloaded\n" +
                                "after asking when this Builder is older. It goes back to the previous version by itself when\n" +
                                "anything fails before the new one is open.\n" +
                                "--version prints this Builder's version, followed by the commit it was built from for a\n" +
                                "downloaded release. A release only installs from source at that same version.";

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

        if (arguments is ["--upgrade", "database", .. var upgradeOptions])
        {
            context.Upgrade = new UpgradeRequest { Project = ReadOptions(upgradeOptions, "--project").GetValueOrDefault("--project") };

            return true;
        }

        if (arguments is ["--update", .. var updateOptions])
        {
            var folder = ReadOptions(updateOptions, "--settings").GetValueOrDefault("--settings");
            context.Update = new UpdateRequest { SettingsFolder = folder is null ? null : Resolve(folder, context) };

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
        var values = ReadOptions(options, "--project", "--name", "--to", "--type");

        if (values.TryGetValue("--type", out var type))
        {
            // A regular backup goes where setup put the repository, and pgBackRest names it.
            if (values.ContainsKey("--name") || values.ContainsKey("--to")) throw new ArgumentException(Usage);

            var project = values.GetValueOrDefault("--project");

            if (type == "auto") return new BackupRequest { Project = project, Automatic = true };

            if (type == "test") return new BackupRequest { Project = project, TestRestore = true };

            return new BackupRequest { Project = project, Kind = ParseKind(type) };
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

    private static BackupKind ParseKind(string type) => type switch
    {
        "full" => BackupKind.Full,
        "incremental" => BackupKind.Incremental,
        _ => throw new ArgumentException(Usage),
    };

    private static Dictionary<string, string> ReadOptions(string[] options, params string[] allowed)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        for (var index = 0; index < options.Length; index += 2)
        {
            if (!allowed.Contains(options[index]) || index + 1 == options.Length || !values.TryAdd(options[index], options[index + 1]))
            {
                throw new ArgumentException(Usage);
            }
        }

        return values;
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
