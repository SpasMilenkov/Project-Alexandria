namespace Builder.Updates.Models;

// An image of the old version, kept under a second name because the build takes over the first.
public sealed record KeptImage
{
    public required string Name { get; init; }
    public required string KeptAs { get; init; }
    public required string Id { get; init; }
}
