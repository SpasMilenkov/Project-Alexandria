namespace Builder.Updates.Models;

// How Alexandria's server container is doing while it starts.
public sealed record ServerState
{
    public required string Status { get; init; }
    public required string Health { get; init; }
    public required int Restarts { get; init; }

    // Docker starts a crashed container again, so one that runs may already have failed.
    public bool Failed => Restarts > 0 || Status is not ("running" or "created");

    public bool Ready => Status == "running" && Health is "healthy" or "";
}
