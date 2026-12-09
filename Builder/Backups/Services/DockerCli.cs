using System.Diagnostics;
using Builder.Common;

namespace Builder.Backups.Services;

// Runs docker for the database tasks and turns a failure into a message its user can act on.
internal sealed class DockerCli(IProcessRunner runner)
{
    public ProcessResult Run(IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken) =>
        runner.Run(Command(arguments), timeout, cancellationToken);

    public ProcessResult RunToStream(IReadOnlyList<string> arguments, Stream output, TimeSpan timeout, CancellationToken cancellationToken) =>
        runner.RunToStream(Command(arguments), output, timeout, cancellationToken);

    public static ProcessResult Require(ProcessResult result, string problem)
    {
        if (result.TimedOut) throw new BackupException(problem + " Docker took too long to answer.");

        if (!result.Succeeded) throw new BackupException(problem + SnapshotScript.Detail(result.StandardError));

        return result;
    }

    // Asked over TCP because the image first runs a setup server that only listens on its socket.
    public void WaitForDatabase(string container, string name, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var query = TimeSpan.FromSeconds(30);
        var waited = Stopwatch.StartNew();

        while (!Run(["exec", container, "sh", "-c", "pg_isready --quiet --host=127.0.0.1 --username=\"${POSTGRES_USER:-postgres}\""],
                   query, cancellationToken).Succeeded)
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
    private static ProcessStartInfo Command(IReadOnlyList<string> arguments)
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

        return info;
    }
}
