using System.Diagnostics;
using Builder.Common;

namespace Builder.Backups.Services;

// Runs docker for the database tasks and turns a failure into a message its user can act on.
internal sealed class DockerCli(IProcessRunner runner)
{
    // A secret goes in the environment, because arguments show up in the host's process list.
    public ProcessResult Run(IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? environment = null) =>
        runner.Run(Command(arguments, environment), timeout, cancellationToken);

    public ProcessResult RunToStream(IReadOnlyList<string> arguments, Stream output, TimeSpan timeout, CancellationToken cancellationToken) =>
        runner.RunToStream(Command(arguments, null), output, timeout, cancellationToken);

    public static ProcessResult Require(ProcessResult result, string problem)
    {
        if (result.TimedOut) throw new BackupException(problem + " Docker took too long to answer.");

        if (!result.Succeeded) throw new BackupException(problem + SnapshotScript.Detail(result.StandardError));

        return result;
    }

    // Asked over TCP because the image first runs a setup server that only listens on its socket.
    public void WaitForDatabase(string container, string name, TimeSpan timeout, CancellationToken cancellationToken)
    {
        // With the database named, because without one Postgres logs that a database is missing.
        const string ready = "pg_isready --quiet --host=127.0.0.1 --username=\"${POSTGRES_USER:-postgres}\" " +
                             "--dbname=\"${POSTGRES_DB:-${POSTGRES_USER:-postgres}}\"";
        var query = TimeSpan.FromSeconds(30);
        var waited = Stopwatch.StartNew();

        while (!Run(["exec", container, "sh", "-c", ready], query, cancellationToken).Succeeded)
        {
            if (Run(["inspect", "--format", "{{.State.Running}}", container], query, cancellationToken).StandardOutput.Trim() != "true")
            {
                throw new BackupException($"{name} stopped while it was starting.");
            }

            if (waited.Elapsed > timeout) throw new BackupException($"{name} did not become ready.");

            cancellationToken.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(250));
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    // In a session of its own, because Ctrl+C and a closed terminal reach every process in the
    // terminal's session. Only the cancellation token decides which commands are interrupted.
    private static ProcessStartInfo Command(IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string>? environment)
    {
        var info = new ProcessStartInfo
        {
            FileName = "setsid",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            ArgumentList = { "docker" },
        };

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        if (environment is not null)
        {
            foreach (var (name, value) in environment)
            {
                info.Environment[name] = value;
            }
        }

        return info;
    }
}
