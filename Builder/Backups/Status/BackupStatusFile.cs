using System.Diagnostics;
using System.Text.Json;
using Builder.Common;

namespace Builder.Backups.Status;

// One file per stack in a folder beside its Compose file, so stacks started from the same folder
// keep apart. The API mounts the folder rather than the file, because a file mount would keep
// showing the old file after an atomic replace.
public static class BackupStatusFile
{
    public const string FolderName = "backup-status";

    // Readable by the API's user in its container, which is not the Builder's user.
    private const UnixFileMode Readable = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    public static string PathFor(string workingDirectory, string project) => Path.Combine(workingDirectory, FolderName, project + ".json");

    // Null when there is none yet, or when it cannot be read, which only loses what the next report rewrites.
    public static BackupStatus? Read(string path)
    {
        if (!File.Exists(path)) return null;

        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(path), BackupStatusJsonContext.Default.BackupStatus);
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"The backup status {path} could not be read and is written anew: {error.Message}");

            return null;
        }
    }

    public static void Write(string path, BackupStatus status)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        ProtectedFile.WriteAtomic(path, JsonSerializer.Serialize(status, BackupStatusJsonContext.Default.BackupStatus), Readable);
    }
}
