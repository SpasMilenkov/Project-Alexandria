using System.Text.Json;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Common;
using Builder.Updates.Models;

namespace Builder.Updates.Services;

// The versions folder inside the settings folder: each version's files, the record of the last
// update and the settings it replaced.
public sealed class UpdateFolder(string settingsFolder)
{
    private const string FolderName = "versions";
    private const string RecordName = "update.json";
    private const string LockName = "update.lock";

    private readonly string _root = Path.Combine(settingsFolder, FolderName);

    public string PreviousSettings => Path.Combine(_root, "previous-settings");

    // Holds the new Compose file and its environment only while the images are built.
    public string Staged => Path.Combine(_root, "staged");

    // Holds a new release only until it is complete.
    public string Download => Path.Combine(_root, "download");

    public string ForVersion(string label) => Path.Combine(_root, label);

    public UpdateRecord? Read()
    {
        var path = Path.Combine(_root, RecordName);

        if (!File.Exists(path)) return null;

        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(path), UpdateJsonContext.Default.UpdateRecord);
        }
        catch (JsonException error)
        {
            throw new UpdateException($"The record of the last update, {path}, is damaged: {error.Message}");
        }
    }

    // The update that was cut off, or null when there is none.
    public UpdateRecord? Unfinished() => Read() is { Phase: not UpdatePhase.Finished } record ? record : null;

    // For tools that replace the database. Going back would replace it again with the copy from before
    // the update, and finishing still has to send the changes the database holds back.
    public static void RequireSettled(string settingsFolder)
    {
        if (settingsFolder.Length == 0) return;

        try
        {
            if (new UpdateFolder(settingsFolder).Read() is { Phase: UpdatePhase.Switching or UpdatePhase.GoingBack or UpdatePhase.Opening })
            {
                throw new BackupException(UpdateText.SettleFirst);
            }
        }
        catch (UpdateException error)
        {
            throw new BackupException(error.Message);
        }
    }

    public UpdateRecord Save(UpdateRecord record)
    {
        PrivateStorage.CreateFolder(_root);
        ProtectedFile.WriteAtomic(Path.Combine(_root, RecordName), JsonSerializer.Serialize(record, UpdateJsonContext.Default.UpdateRecord));

        return record;
    }

    public void Forget() => File.Delete(Path.Combine(_root, RecordName));

    public FileStream Lock()
    {
        PrivateStorage.CreateFolder(_root);

        try
        {
            return new FileStream(Path.Combine(_root, LockName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            throw new UpdateException("Another update of this installation is running. Wait for it to finish.");
        }
    }

    public static void Remove(string folder)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    // Leaves only the version that runs, the one before it and whatever is being installed.
    public void RemoveVersionsExcept(IReadOnlyCollection<string> folders)
    {
        if (!Directory.Exists(_root)) return;

        foreach (var folder in Directory.GetDirectories(_root).Where(folder => Directory.Exists(Path.Combine(folder, ReleaseFolder.SourceName))))
        {
            if (!folders.Any(kept => IsWithin(kept, folder))) Remove(folder);
        }
    }

    private static bool IsWithin(string path, string folder) =>
        path == folder || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal);
}
