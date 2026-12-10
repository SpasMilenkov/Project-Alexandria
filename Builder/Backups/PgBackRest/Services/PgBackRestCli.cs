using Builder.Backups.Services;

namespace Builder.Backups.PgBackRest.Services;

// What the backup and the restore share when they run Docker for pgBackRest.
internal static class PgBackRestCli
{
    public const string HelperLabel = "dev.alexandria.backup-helper";

    // A short-lived container of the database's image, without a network, found by its label if it survives.
    public static string[] Helper =>
        ["run", "--rm", "--network", "none", "--pull", "never", "--label", $"{HelperLabel}={Environment.UserName}"];

    // pgBackRest's own error says what went wrong, so it replaces Docker's last lines when there is one.
    public static string Require(DockerCli docker, IReadOnlyList<string> arguments, TimeSpan timeout, string problem,
        CancellationToken cancellationToken)
    {
        var result = docker.Run(arguments, timeout, cancellationToken);

        if (!result.Succeeded && !result.TimedOut && FirstLine(result.StandardError, "ERROR: ") is { } error)
        {
            // A general error such as "no database found" has its cause in the warning before it.
            var cause = FirstLine(result.StandardOutput, "WARN: ") is { } warning ? $" ({warning})" : string.Empty;

            throw new BackupException($"{problem} {error}{cause}");
        }

        return DockerCli.Require(result, problem).StandardOutput;
    }

    // The first such line, as in "P00  ERROR: [039]: unable to ...", without its prefix.
    private static string? FirstLine(string output, string marker)
    {
        const int maxLength = 300;
        var line = output.Split('\n').Select(text => text.Trim()).FirstOrDefault(text => text.Contains(marker, StringComparison.Ordinal));

        if (line is null) return null;

        var text = line[(line.IndexOf(marker, StringComparison.Ordinal) + marker.Length)..];

        return text.Length <= maxLength ? text : text[..maxLength] + "…";
    }
}
