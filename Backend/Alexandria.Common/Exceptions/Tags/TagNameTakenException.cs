namespace Alexandria.Common.Exceptions.Tags;

public sealed class TagNameTakenException(string name)
    : ConflictException($"Tag '{name}' already exists.", "Name")
{
    public string Name { get; } = name;
}