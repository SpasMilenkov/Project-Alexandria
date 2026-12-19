namespace Builder.Updates.Models;

// One container of the installation as Docker describes it.
public sealed record StackContainer
{
    public required string Id { get; init; }
    public required string Service { get; init; }
    public required string ImageId { get; init; }

    // The name the container was created from, such as alexandria-1a2b-api.
    public required string ImageName { get; init; }
    public required bool Running { get; init; }

    // Physical volume names by the path they are mounted at.
    public IReadOnlyDictionary<string, string> Volumes { get; init; } = new Dictionary<string, string>();
}
