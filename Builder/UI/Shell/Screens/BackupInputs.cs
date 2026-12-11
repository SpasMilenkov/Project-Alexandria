using Builder.Backups;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.UI.Shell.Input;
using Builder.UI.Shell.Screens.Components;
using Builder.Workflow;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens;

// Questions the backup setup, the recovery and the restore share. Each returns null after Esc.
internal static class BackupInputs
{
    public static string? Choose(Shell shell, IRenderable header, string title, IReadOnlyList<string> options, Func<string, string>? describe = null)
    {
        var choice = Widgets.AskSingleSelect(shell, header, title, options, option => option,
            detailFor: describe is null ? null : option => Views.Note(describe(option)));

        shell.TakeEscape();

        return choice;
    }

    public static string? Folder(Shell shell, IRenderable header, string label, string initial, Func<string, string?> validate)
    {
        var launchDirectory = shell.Context.LaunchDirectory;
        var input = Widgets.AskText(shell, header, new TextFieldSpec
        {
            Label = label,
            Initial = initial,
            Validator = value => PathResolver.TryResolve(value, launchDirectory, out var path, out var error) ? validate(path) : error,
        });

        if (shell.TakeEscape()) return null;

        PathResolver.TryResolve(input, launchDirectory, out var folder, out _);

        return folder;
    }

    public static S3Repository? Bucket(Shell shell, string title)
    {
        string[] notes = ["Any S3-compatible storage works. The key needs to list, read, write and delete in this bucket only."];

        if (Text(shell, title, notes, "Endpoint", "For example s3.eu-central-003.backblazeb2.com, or minio.lan:9000 with a port", Endpoint) is not { } endpoint)
        {
            return null;
        }

        if (Text(shell, title, notes, "Bucket", null, Required) is not { } bucket) return null;
        if (Text(shell, title, notes, "Region", "Use the provider's region, or us-east-1 when it names none.", Required) is not { } region) return null;
        if (Text(shell, title, notes, "Access key ID", null, Required) is not { } accessKey) return null;
        if (Text(shell, title, notes, "Secret access key", "Stored only in the backup container's settings.", Required, secret: true) is not { } secretKey) return null;

        return new S3Repository
        {
            Endpoint = endpoint.Trim(),
            Bucket = bucket.Trim(),
            Region = region.Trim(),
            AccessKey = accessKey.Trim(),
            SecretKey = secretKey.Trim(),
        };
    }

    public static string? Text(Shell shell, string title, string[] notes, string label, string? hint, Func<string, string?> validate,
        bool secret = false, string? initial = null)
    {
        var value = Widgets.AskText(shell, Views.Heading(title, notes), new TextFieldSpec
        {
            Label = label,
            Hint = hint,
            Secret = secret,
            Validator = validate,
            Initial = initial ?? string.Empty,
        });

        return shell.TakeEscape() ? null : value;
    }

    private static string? Required(string value) => string.IsNullOrWhiteSpace(value) ? "This is needed." : null;

    private static string? Endpoint(string value)
    {
        if (Required(value) is { } missing) return missing;

        try
        {
            PgBackRestConfig.Endpoint(value);

            return null;
        }
        catch (BackupException error)
        {
            return error.Message;
        }
    }
}
