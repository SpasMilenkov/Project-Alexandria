using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Builder.Backups.Models;

namespace Builder.Backups.Files;

// The files of one backup folder.
internal static class BackupFiles
{
    public const string Archive = "database.tar";
    public const string Checksums = "SHA256SUMS";
    public const string Readme = "README.txt";
    public const string DumpEntry = "database.dump";
    public const string ManifestEntry = "manifest.json";

    private const string ReadmeText =
        """
        Alexandria database backup
        ==========================

        This folder holds a copy of Alexandria's database: accounts, file names, folders, tags,
        playlists, history and the searchable text of documents. It does NOT hold the uploaded
        files themselves.

        It also contains password hashes. Keep it private.

        Check that nothing is damaged
        -----------------------------

            sha256sum -c SHA256SUMS

        Open it without Alexandria
        --------------------------

            tar xf database.tar

        manifest.json lists when the backup was made, the Postgres version and the number of rows
        in every table. database.dump is a pg_dump archive in custom format. To load it into an
        empty database, on the same Postgres version or a newer one:

            pg_restore --exit-on-error --no-owner --no-privileges --username=<user> --dbname=<database> database.dump

        """;

    public static void WriteArchive(string folder, string dumpPath, BackupManifest manifest)
    {
        using var file = PrivateStorage.CreateFile(Path.Combine(folder, Archive));

        using (var archive = new TarWriter(file, TarEntryFormat.Pax, leaveOpen: true))
        {
            using var description = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(manifest, BackupJsonContext.Default.BackupManifest));
            WriteEntry(archive, ManifestEntry, description, manifest.CreatedAt);

            using var dump = File.OpenRead(dumpPath);
            WriteEntry(archive, DumpEntry, dump, manifest.CreatedAt);
        }

        file.Flush(flushToDisk: true);
    }

    public static BackupManifest ReadManifest(string folder)
    {
        using var file = File.OpenRead(Path.Combine(folder, Archive));
        using var archive = new TarReader(file);

        while (archive.GetNextEntry() is { } entry)
        {
            if (entry.Name == ManifestEntry && entry.DataStream is { } content)
            {
                return JsonSerializer.Deserialize(content, BackupJsonContext.Default.BackupManifest)!;
            }
        }

        throw new BackupException($"The backup in {folder} has no {ManifestEntry}.");
    }

    public static void WriteReadme(string folder) => WriteText(Path.Combine(folder, Readme), ReadmeText);

    // The format sha256sum reads, so a backup can be checked without Alexandria.
    public static void WriteChecksums(string folder)
    {
        var lines = Directory.GetFiles(folder).Order(StringComparer.Ordinal)
            .Select(path => $"{Hash(path)}  {Path.GetFileName(path)}\n");

        WriteText(Path.Combine(folder, Checksums), string.Concat(lines));
    }

    public static void Verify(string folder)
    {
        foreach (var line in File.ReadLines(Path.Combine(folder, Checksums)))
        {
            var (hash, file) = (line[..64], line[66..]);

            if (Hash(Path.Combine(folder, file)) != hash)
            {
                throw new BackupException($"{file} was damaged while it was being saved. Check the drive and try again.");
            }
        }
    }

    public static void Copy(string source, string destination)
    {
        foreach (var path in Directory.GetFiles(source))
        {
            using var from = File.OpenRead(path);
            using var to = PrivateStorage.CreateFile(Path.Combine(destination, Path.GetFileName(path)));
            from.CopyTo(to);
            to.Flush(flushToDisk: true);
        }
    }

    // Built by hand because the writer's own file entries carry the local user and group names.
    private static void WriteEntry(TarWriter archive, string name, Stream content, DateTimeOffset modified) =>
        archive.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name)
        {
            DataStream = content,
            Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            ModificationTime = modified,
        });

    private static void WriteText(string path, string text)
    {
        using var file = PrivateStorage.CreateFile(path);
        file.Write(Encoding.UTF8.GetBytes(text));
        file.Flush(flushToDisk: true);
    }

    private static string Hash(string path)
    {
        using var file = File.OpenRead(path);

        return Convert.ToHexStringLower(SHA256.HashData(file));
    }
}
