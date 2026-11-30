namespace Alexandria.Dto.Directories;

/// <summary>One live folder of a subtree, with just enough to walk it.</summary>
public sealed record DirectoryTreeNode
{
    public required Guid Id { get; init; }
    public Guid? ParentId { get; init; }
}
