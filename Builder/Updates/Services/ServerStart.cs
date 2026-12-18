using System.Globalization;
using Builder.Deployment;
using Builder.Updates.Models;

namespace Builder.Updates.Services;

// Waits for Alexandria's server, which changes the database's structure before it answers. That can
// take longer than any fixed limit, and Docker already calls the server unhealthy meanwhile.
public sealed class ServerStart(IUpdateDocker docker, TimeProvider time)
{
    internal TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);

    // Counted from the last moment the database was seen changing.
    internal TimeSpan Patience { get; init; } = DeploymentSteps.ReadinessTimeout;

    public void Wait(string project, Action<string> output, CancellationToken cancellationToken)
    {
        var waitingSince = time.GetTimestamp();
        long? changingSince = null;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var server = docker.ReadServer(project, cancellationToken);

            if (server.Failed)
            {
                throw new UpdateException(changingSince is null
                    ? "Alexandria's server stopped while it was starting."
                    : "Alexandria's server stopped while it was changing the database's structure.");
            }

            if (server.Ready) return;

            if (docker.IsMigrating(project, cancellationToken))
            {
                changingSince ??= time.GetTimestamp();
                waitingSince = time.GetTimestamp();
                output("Changing the database's structure for " +
                       time.GetElapsedTime(changingSince.Value).ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture));
            }
            else if (time.GetElapsedTime(waitingSince) > Patience)
            {
                throw new UpdateException("Alexandria's server did not become ready.");
            }

            cancellationToken.WaitHandle.WaitOne(PollInterval);
        }
    }
}
