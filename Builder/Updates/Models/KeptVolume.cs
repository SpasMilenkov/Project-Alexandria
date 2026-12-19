namespace Builder.Updates.Models;

public sealed record KeptVolume
{
    public required string Name { get; init; }
    public required string KeptAs { get; init; }
}
