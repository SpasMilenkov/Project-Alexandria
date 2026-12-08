namespace Builder.Backups.Files;

// Where backups are worked on and where they end up.
public sealed class BackupFolders
{
    public string Default { get; init; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "alexandria-backups");

    // Not verified, because a folder that does not exist yet would come back as an empty path.
    public string Work { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "alexandria-installer", "backups");

    internal Func<string, long> FreeBytes { get; init; } = path => new DriveInfo(path).AvailableFreeSpace;

    // Only the default folder is created. A missing folder elsewhere is more likely a drive that is
    // not connected, and creating it would quietly put the backup on this machine's own disk.
    public string? Validate(string folder)
    {
        if (File.Exists(folder)) return "This is a file. Choose a folder.";

        if (Directory.Exists(folder) || folder == Default) return null;

        return "This folder does not exist. Create it first, or check that its drive is connected.";
    }

    // Compares mount points, so two partitions of one disk still count as different.
    public static bool ShareDisk(string first, string second) => MountOf(first) == MountOf(second);

    private static string MountOf(string path) => DriveInfo.GetDrives()
        .Select(drive => drive.RootDirectory.FullName)
        .Where(root => IsWithin(path, root))
        .MaxBy(root => root.Length) ?? string.Empty;

    private static bool IsWithin(string path, string root)
    {
        var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;

        return path == root || path.StartsWith(prefix, StringComparison.Ordinal);
    }
}
