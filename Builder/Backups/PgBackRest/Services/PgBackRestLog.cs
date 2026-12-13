using System.Globalization;

namespace Builder.Backups.PgBackRest.Services;

// Reads what pgBackRest left in the database container's log, as `docker logs --timestamps` prints it.
internal static class PgBackRestLog
{
    // pgBackRest's own wording, when archive-push-queue-max is reached.
    private const string Dropped = "dropped WAL file";

    public static DateTimeOffset? LastDroppedChange(string logs)
    {
        DateTimeOffset? last = null;

        foreach (var line in logs.Split('\n'))
        {
            if (!line.Contains(Dropped, StringComparison.Ordinal)) continue;

            var stamp = line.Split(' ', 2)[0];

            if (!DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)) continue;

            if (last is null || at > last) last = at;
        }

        return last;
    }
}
