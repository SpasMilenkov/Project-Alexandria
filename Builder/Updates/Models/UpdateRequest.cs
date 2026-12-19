namespace Builder.Updates.Models;

// What `--update` asks for. Without a folder the installation is chosen on the screen.
public sealed record UpdateRequest
{
    public string? SettingsFolder { get; init; }
}
