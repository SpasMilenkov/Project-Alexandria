namespace Builder.Upgrades.Models;

// The running database next to what its Compose file now asks for.
public sealed record UpgradeTarget
{
    public required int CurrentVersion { get; init; }
    public required string CurrentVolume { get; init; }
    public required string NewVolume { get; init; }

    // The files and project the stack was started with, so Compose changes that stack and no other.
    public required IReadOnlyList<string> ComposeArguments { get; init; }
}
