namespace Builder.Upgrades.Models;

// What `--upgrade database` was asked for.
public sealed record UpgradeRequest
{
    public string? Project { get; init; }
}
