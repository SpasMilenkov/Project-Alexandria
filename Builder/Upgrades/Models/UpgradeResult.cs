namespace Builder.Upgrades.Models;

public sealed record UpgradeResult
{
    public required int FromVersion { get; init; }
    public required int ToVersion { get; init; }
    public required int Tables { get; init; }
    public required long Rows { get; init; }
    public required string BackupFolder { get; init; }
    public required string OldVolume { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
}
