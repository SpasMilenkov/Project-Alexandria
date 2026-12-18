namespace Builder.Updates.Models;

// What an update has done so far, saved before each step that matters. It is all a later run needs
// to put the old version back or to finish, and afterwards it lists what is kept of the old version.
public sealed record UpdateRecord
{
    public required UpdatePhase Phase { get; init; }
    public required string Project { get; init; }
    public required string From { get; init; }
    public required string To { get; init; }
    public required DateTimeOffset StartedAt { get; init; }

    // The services that existed before, so those the new version added can be removed again.
    public required IReadOnlyList<string> Services { get; init; }

    // An image of the old version that can copy volumes.
    public required string HelperImage { get; init; }

    public IReadOnlyList<KeptImage> Images { get; init; } = [];

    // Named before the first one is copied, so half a copy can be removed again.
    public IReadOnlyList<KeptVolume> Volumes { get; init; } = [];

    // True once every volume and the settings are copied. Before that nothing has been changed.
    public bool Kept { get; init; }

    public bool SchedulePaused { get; init; }

    // The database's change files wait until the new version stays.
    public string? HeldStanza { get; init; }
}
