using System.Diagnostics;
using Builder.Updates.Models;

namespace Builder.Updates.Services;

// Looks for a newer release beside the welcome screen, which never waits for it. Without an answer
// there is no notice, and the update itself says what went wrong.
public sealed class UpdateNotice(Func<CancellationToken, AvailableRelease> findNewest, Version? current, Func<AvailableRelease, bool> isInstalled,
    bool enabled, Func<bool, bool> save)
{
    private volatile AvailableRelease? _newer;

    // A Builder that runs from a checkout is updated with the checkout.
    public bool Available => current is not null;

    public bool Enabled { get; private set; } = enabled;

    public AvailableRelease? Newer => Enabled ? _newer : null;

    // Called once a newer release was found, from the thread that looked for it
    public Action? Found { get; set; }

    public Task Start(CancellationToken cancellationToken)
    {
        if (!Available || !Enabled) return Task.CompletedTask;

        return Task.Run(() =>
        {
            try
            {
                var newest = findNewest(cancellationToken);

                // An old Builder can be started again after the installation has moved on.
                if (newest.Number <= current || isInstalled(newest)) return;

                _newer = newest;
                Found?.Invoke();
            }
            catch (Exception error)
            {
                Trace.TraceInformation("No notice about new versions: " + error.Message);
            }
        }, CancellationToken.None);
    }

    // False when the choice could not be saved, so it only counts until this Builder ends.
    public bool Switch(CancellationToken cancellationToken)
    {
        Enabled = !Enabled;
        Start(cancellationToken);

        return save(Enabled);
    }
}
