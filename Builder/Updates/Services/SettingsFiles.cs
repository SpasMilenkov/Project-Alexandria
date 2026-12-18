using Builder.Backups.Files;

namespace Builder.Updates.Services;

// Copies the files the Builder writes into a settings folder aside, and puts them back. The folder can
// be a checkout, so nothing else in it is touched.
internal static class SettingsFiles
{
    private const string AbsentName = "absent.txt";

    public static readonly IReadOnlyList<string> Paths =
    [
        ".env", "docker-compose.yml", "garage.toml", "alexandria-config.json", ".alexandria-generation.json", "INSTALLATION.txt",
        "rabbitmq/rabbitmq.conf", "rabbitmq/definitions.json", "prometheus/prometheus.yml", "prometheus/secrets/garage-metrics-token",
        "nginx/nginx.conf", "nginx/CLIENT-TRUST.txt", "nginx/certs/server.crt", "nginx/certs/server.key",
        "nginx/certs/local-ca.crt", "nginx/certs/local-ca.key", "nginx/certs/import-source.sha256",
    ];

    public static void Keep(string settingsFolder, string destination)
    {
        UpdateFolder.Remove(destination);
        PrivateStorage.CreateFolder(destination);
        var absent = new List<string>();

        foreach (var path in Paths)
        {
            var source = Path.Combine(settingsFolder, path);

            if (File.Exists(source))
            {
                Copy(source, Path.Combine(destination, path));
            }
            else
            {
                absent.Add(path);
            }
        }

        File.WriteAllLines(Path.Combine(destination, AbsentName), absent);
    }

    public static void PutBack(string kept, string settingsFolder)
    {
        var list = Path.Combine(kept, AbsentName);

        // Written last, so without it the copy is not complete.
        if (!File.Exists(list)) throw new UpdateException($"The copy of the previous settings in {kept} is not complete.");

        foreach (var path in File.ReadAllLines(list).Select(path => Path.Combine(settingsFolder, path)).Where(File.Exists))
        {
            File.Delete(path);
        }

        foreach (var path in Paths.Where(path => File.Exists(Path.Combine(kept, path))))
        {
            Copy(Path.Combine(kept, path), Path.Combine(settingsFolder, path));
        }
    }

    // Replaced by a rename, so an interruption never leaves half a file.
    private static void Copy(string source, string destination)
    {
        var partial = destination + ".partial";
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, partial, overwrite: true);
        File.Move(partial, destination, overwrite: true);
    }
}
