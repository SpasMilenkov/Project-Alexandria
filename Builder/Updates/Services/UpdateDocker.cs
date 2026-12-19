using System.Diagnostics;
using System.Globalization;
using Builder.Backups;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Services;
using Builder.Common;
using Builder.Updates.Models;

namespace Builder.Updates.Services;

public sealed class UpdateDocker(IProcessRunner runner) : IUpdateDocker
{
    private const string ServerService = "api";
    private const string DatabaseService = "postgres";

    // EF Core holds this lock for as long as migrations run. Reading the table itself would wait for it.
    private const string MigratingQuery =
        "SELECT count(*) FROM pg_locks WHERE relation = to_regclass('public.\"__EFMigrationsHistory\"') " +
        "AND mode = 'AccessExclusiveLock' AND granted";

    private static readonly string ListFormat = string.Join('\t',
        "{{.ID}}", "{{.Label \"com.docker.compose.service\"}}", "{{.Label \"com.docker.compose.oneoff\"}}",
        "{{.Label \"com.docker.compose.project.working_dir\"}}");

    private const string InspectFormat =
        "{{.Id}}\t{{.Image}}\t{{.Config.Image}}\t{{.State.Running}}\t" +
        "{{range .Mounts}}{{if eq .Type \"volume\"}}{{.Destination}}={{.Name}};{{end}}{{end}}";

    private const string StateFormat = "{{.State.Status}}\t{{.RestartCount}}\t{{if .State.Health}}{{.State.Health.Status}}{{end}}";

    private readonly DockerCli _docker = new(runner);

    internal TimeSpan QueryTimeout { get; init; } = TimeSpan.FromMinutes(1);

    // Longer than any service's own grace period, after which Docker ends it.
    internal TimeSpan StopTimeout { get; init; } = TimeSpan.FromMinutes(5);
    internal TimeSpan TransferTimeout { get; init; } = TimeSpan.FromHours(2);

    public IReadOnlyList<StackContainer> ReadContainers(string project, CancellationToken cancellationToken)
    {
        // Images built by Compose carry its labels, so a helper started from one does too. Only
        // Compose's own containers have a working directory.
        var listed = Require(["ps", "--all", "--no-trunc", "--filter", "label=com.docker.compose.project=" + project, "--format", ListFormat],
                QueryTimeout, "Docker could not list Alexandria's containers.", cancellationToken)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r').Split('\t'))
            .Where(fields => fields.Length == 4 && !fields[2].Equals("true", StringComparison.OrdinalIgnoreCase) && fields[3].Length > 0)
            .ToDictionary(fields => fields[0], fields => fields[1], StringComparer.Ordinal);

        if (listed.Count == 0) return [];

        return Require(["inspect", "--format", InspectFormat, .. listed.Keys], QueryTimeout,
                "Docker could not describe Alexandria's containers.", cancellationToken)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r').Split('\t'))
            .Select(fields => new StackContainer
            {
                Id = fields[0],
                Service = listed[fields[0]],
                ImageId = fields[1],
                ImageName = fields[2],
                Running = fields[3] == "true",
                Volumes = fields[4].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(mount => mount.Split('=', 2))
                    .ToDictionary(mount => mount[0], mount => mount[1], StringComparer.Ordinal),
            })
            .ToArray();
    }

    public (long Used, long Free) Measure(string helperImage, IReadOnlyList<string> volumes, CancellationToken cancellationToken)
    {
        var mounts = volumes.SelectMany((volume, index) => new[] { "--volume", $"{volume}:/volumes/{index}:ro" });
        var lines = Require([.. PgBackRestCli.Helper, .. mounts, "--entrypoint", "sh", helperImage, "-c",
                "du -sk /volumes | cut -f1 && df -Pk /volumes/0 | tail -n 1"], TransferTimeout,
                "The size of Alexandria's data could not be measured.", cancellationToken)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var disk = lines.Length == 2 ? lines[1].Split(' ', StringSplitOptions.RemoveEmptyEntries) : [];

        if (disk.Length < 4 ||
            !long.TryParse(lines[0], NumberStyles.None, CultureInfo.InvariantCulture, out var usedKb) ||
            !long.TryParse(disk[3], NumberStyles.None, CultureInfo.InvariantCulture, out var freeKb))
        {
            throw new BackupException("The size of Alexandria's data and the free space could not be read.");
        }

        return (usedKb * 1024, freeKb * 1024);
    }

    public long MeasureImages(IReadOnlyList<string> imageIds, CancellationToken cancellationToken)
    {
        if (imageIds.Count == 0) return 0;

        return Require(["image", "inspect", "--format", "{{.Size}}", .. imageIds], QueryTimeout,
                "Docker could not describe Alexandria's images.", cancellationToken)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Sum(line => long.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out var size) ? size : 0);
    }

    // Each container gets the grace period its Compose file gave it.
    public void Stop(IReadOnlyList<string> containers, CancellationToken cancellationToken)
    {
        if (containers.Count > 0) Require(["stop", .. containers], StopTimeout, "Alexandria could not be stopped.", cancellationToken);
    }

    public void RemoveContainers(IReadOnlyList<string> containers, CancellationToken cancellationToken)
    {
        if (containers.Count > 0) Require(["rm", "--force", .. containers], StopTimeout, "The new version's containers could not be removed.", cancellationToken);
    }

    public void TagImage(string image, string name, CancellationToken cancellationToken) =>
        Require(["tag", image, name], QueryTimeout, $"The image {name} could not be named.", cancellationToken);

    public void RemoveImageName(string name, CancellationToken cancellationToken) =>
        RemoveExisting(["image", "rm", name], $"The image {name} could not be removed.", cancellationToken);

    public void CopyVolume(string helperImage, string source, string target, CancellationToken cancellationToken)
    {
        // Docker would create a missing source, and its emptiness would then replace the target.
        Require(["volume", "inspect", source], QueryTimeout, $"The volume {source} was not found, so {target} was left as it is.", cancellationToken);
        var container = "alexandria-copy-" + Guid.NewGuid().ToString("N");

        try
        {
            Require([.. PgBackRestCli.Helper, "--name", container, "--volume", $"{source}:/source:ro", "--volume", $"{target}:/target",
                    "--entrypoint", "sh", helperImage, "-c", "find /target -mindepth 1 -delete && cp -a /source/. /target/"], TransferTimeout,
                $"The volume {source} could not be copied to {target}.", cancellationToken);
        }
        catch (Exception)
        {
            EndCopy(container);

            throw;
        }
    }

    public void RemoveVolume(string volume, CancellationToken cancellationToken) =>
        RemoveExisting(["volume", "rm", volume], $"The volume {volume} could not be removed.", cancellationToken);

    // With archiving on and no command, Postgres keeps every change file until it gets one. Sent
    // before the new version stays, they would clash with what the old one writes after going back.
    // Postgres uses the last line for a setting, and changing it later removes the others.
    public void HoldChanges(BackupStack stack, CancellationToken cancellationToken) =>
        Require([.. PgBackRestCli.Helper, "--user", "postgres", "--volume", $"{stack.DataVolume}:/var/lib/postgresql", "--entrypoint", "sh", stack.Image, "-c",
                "printf \"archive_command = ''\\n\" >> \"$1/postgresql.auto.conf\"", "sh", stack.DataPath], QueryTimeout,
            "The database could not be told to hold its changes back.", cancellationToken);

    public void ReloadDatabase(string container, CancellationToken cancellationToken) =>
        Require(["exec", container, "sh", "-c", Psql, "sh", "SELECT pg_reload_conf()"], QueryTimeout,
            "The database did not take over its settings.", cancellationToken);

    public ServerState ReadServer(string project, CancellationToken cancellationToken)
    {
        var fields = Require(["inspect", "--format", StateFormat, Container(project, ServerService, cancellationToken)], QueryTimeout,
            "Docker could not describe Alexandria's server.", cancellationToken).Trim('\n', '\r').Split('\t');

        if (fields.Length != 3 || !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var restarts))
        {
            throw new BackupException("Docker did not say how Alexandria's server is doing.");
        }

        return new ServerState { Status = fields[0], Restarts = restarts, Health = fields[2] };
    }

    public bool IsMigrating(string project, CancellationToken cancellationToken)
    {
        var answer = _docker.Run(["exec", Container(project, DatabaseService, cancellationToken), "sh", "-c", Psql, "sh", MigratingQuery],
            QueryTimeout, cancellationToken);

        if (!answer.Succeeded) Trace.TraceWarning("The database did not say whether it is being changed: " + answer.StandardError.Trim());

        return answer.Succeeded && answer.StandardOutput.Trim() is not ("" or "0");
    }

    private string Container(string project, string service, CancellationToken cancellationToken) =>
        ReadContainers(project, cancellationToken).FirstOrDefault(container => container.Service == service)?.Id
        ?? throw new BackupException($"The container of {service} is missing.");

    // Cancelling or a timeout only ends the docker command, while its container goes on copying.
    private void EndCopy(string container)
    {
        try
        {
            RemoveExisting(["rm", "--force", container], $"The container {container} could not be removed.", CancellationToken.None);
        }
        catch (Exception error)
        {
            Trace.TraceWarning("A copy that did not finish may still be running: " + error.Message);
        }
    }

    // Already gone is what was asked for.
    private void RemoveExisting(IReadOnlyList<string> arguments, string problem, CancellationToken cancellationToken)
    {
        var removed = _docker.Run(arguments, QueryTimeout, cancellationToken);

        if (!removed.Succeeded && !removed.StandardError.Contains("No such", StringComparison.OrdinalIgnoreCase)) DockerCli.Require(removed, problem);
    }

    private string Require(IReadOnlyList<string> arguments, TimeSpan timeout, string problem, CancellationToken cancellationToken) =>
        DockerCli.Require(_docker.Run(arguments, timeout, cancellationToken), problem).StandardOutput;

    private const string Psql =
        "psql --no-psqlrc --no-align --tuples-only --username=\"${POSTGRES_USER:-postgres}\" " +
        "--dbname=\"${POSTGRES_DB:-${POSTGRES_USER:-postgres}}\" --command=\"$1\"";
}
