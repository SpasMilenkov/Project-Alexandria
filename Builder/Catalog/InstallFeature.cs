namespace Builder.Catalog;

public sealed class InstallFeature
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public required string Description { get; init; }
    public required string Cost { get; init; }
    public string? EnvironmentFlag { get; init; }
    public bool DefaultEnabled { get; init; }

    // The release that brought it, so an update can point out what the installed version did not have.
    public string Since { get; init; } = "0.1.0";
}
