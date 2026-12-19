namespace Builder.Docker;

// How far one image is, in words a person can follow.
public sealed record DockerImageProgress
{
    public required string Name { get; init; }

    // Such as "4/9", for an image that is built
    public string? Step { get; init; }

    public string? Activity { get; init; }

    // What of the current download has arrived, such as "45 / 80 MB"
    public string? Amount { get; init; }

    // When the current step began, as a Stopwatch timestamp
    public long Since { get; init; }

    public bool Done { get; init; }
}
